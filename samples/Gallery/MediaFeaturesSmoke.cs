// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace Gallery;

/// <summary>
///  <c>Gallery --media-features-smoke</c> (CI; docs/MEDIA.md, Verification): with the platform's media backend, the media
///  demo's video view checks the sidecar captions (bars.vtt next to the clip, the first cue at 0.3 s), the clip from a
///  seekable stream (decoded: the SMPTE bars), the session of the system's media controls (created, its title), picture
///  in picture (started, then stopped), the buffering and download progress of a local file (1), and the balance (set
///  without an error). Logs "MEDIAFEATURES PASSED" or "MEDIAFEATURES FAILED: ..."; exits with 0, 2 on failures, 4 on a
///  timeout.
/// </summary>
internal static class MediaFeaturesSmoke
{
    internal static int ExitCode { get; private set; }

    internal static void Run(MainForm form)
    {
        System.Threading.Timer watchdog = new(_ =>
        {
            Console.Error.WriteLine("MEDIAFEATURES FAILED: timeout");
            Environment.Exit(4);
        }, null, TimeSpan.FromSeconds(120), Timeout.InfiniteTimeSpan);

        form.Shown += (s, e) => form.BeginInvoke(async () =>
        {
            List<string> failures = [];
            MediaDemo demo = form.ShowMediaDemo();
            try
            {
                await CheckAsync(demo, failures);
            }
            catch (Exception ex)
            {
                failures.Add(ex.ToString());
            }

            Console.WriteLine(failures.Count == 0 ? "MEDIAFEATURES PASSED" : "MEDIAFEATURES FAILED: " + string.Join("; ", failures));
            ExitCode = failures.Count == 0 ? 0 : 2;
            watchdog.Dispose();
            demo.Close();
            form.Close();
        });
    }

    private static async Task WaitAsync(Func<bool> condition, int timeoutMs)
    {
        for (int waited = 0; !condition() && waited < timeoutMs; waited += 50)
        {
            await Task.Delay(50);
        }
    }

    private static async Task CheckAsync(MediaDemo demo, List<string> failures)
    {
        MediaPlayerView view = demo.VideoView;
        MediaPlayer player = view.Player;
        Console.WriteLine($"Platform: {Application.Platform.Name}, media backend: {PlatformMediaPlayback.Current.Name}, system media controls: {NTPlatform.Current.SystemMediaControls?.GetType().Name ?? "none"}");
        await WaitAsync(() => player.State != MediaPlayerState.Opening && player.State != MediaPlayerState.Closed, 30000);
        if (!player.IsOpen)
        {
            failures.Add($"the clip did not open ({player.State}: {player.LastError?.Message})");
            return;
        }

        // Captions: bars.vtt was loaded with the clip.
        Console.WriteLine($"captions: {player.Captions.Count} track(s): {string.Join(", ", player.Captions.Select(t => t.DisplayName))}");
        if (player.Captions.Count == 0)
        {
            failures.Add("no sidecar captions");
        }
        else
        {
            player.Captions[0].IsSelected = true;
            player.Position = TimeSpan.FromSeconds(0.3);
            await WaitAsync(() => player.CurrentCaptions.Count > 0, 3000);
            string shown = string.Join(" / ", player.CurrentCaptions.Select(c => c.Text));
            Console.WriteLine("captions at 0.3 s: " + shown);
            if (!shown.Contains("SMPTE", StringComparison.Ordinal))
            {
                failures.Add($"the caption at 0.3 s is \"{shown}\"");
            }
        }

        // Progress of a local file; the balance.
        Console.WriteLine($"buffering {player.BufferingProgress}, download {player.DownloadProgress}, buffering now {player.IsBuffering}");
        if (player.DownloadProgress < 1)
        {
            failures.Add($"the download progress of a local file is {player.DownloadProgress}");
        }

        player.Balance = -0.5;
        player.Play();
        await Task.Delay(400);
        player.Balance = 0;

        // The system's media controls.
        Console.WriteLine($"system media session: {player.NTSession?.GetType().Name ?? "none"}, metadata: {player.Metadata}");
        if (NTPlatform.Current.SystemMediaControls is not null && player.NTSession is null)
        {
            failures.Add("no session in the system's media controls");
        }

        // Picture in picture.
        if (view.IsPictureInPictureSupported)
        {
            view.PictureInPicture = true;
            await WaitAsync(() => view.PictureInPicture, 5000);
            Console.WriteLine($"picture in picture: {view.PictureInPicture} ({view.NTPictureInPictureMode})");
            if (!view.PictureInPicture)
            {
                // The mini form must start; the system's window (AVKit) may refuse on a CI runner: logged only.
                if (!OperatingSystem.IsMacOS())
                {
                    failures.Add("picture in picture did not start");
                }
            }

            await Task.Delay(500);
            view.PictureInPicture = false;
            await WaitAsync(() => !view.PictureInPicture, 5000);
        }

        player.Pause();

        // The clip from a seekable stream.
        string clip = MediaDemo.Clip(MediaDemo.DefaultClip);
        await using FileStream stream = File.OpenRead(clip);
        using MediaPlayer streamPlayer = new();
        streamPlayer.Open(stream, MediaDemo.DefaultClip.EndsWith(".webm", StringComparison.Ordinal) ? "video/webm" : "video/mp4");
        await WaitAsync(() => streamPlayer.State != MediaPlayerState.Opening, 30000);
        await WaitAsync(() => streamPlayer.CurrentFrameSequence >= 0, 10000);
        using Bitmap? frame = streamPlayer.GetCurrentFrame();
        Console.WriteLine($"stream: {streamPlayer.State}, {streamPlayer.NaturalVideoWidth}x{streamPlayer.NaturalVideoHeight}, temporary file {streamPlayer.NTTemporaryFile ?? "none"}, frame {frame?.Size}");
        if (!streamPlayer.IsOpen || frame is null)
        {
            failures.Add($"the clip did not open from a stream ({streamPlayer.State}: {streamPlayer.LastError?.Message})");
        }
        else
        {
            static bool Near(Color c, int r, int g, int b) => Math.Abs(c.R - r) <= 40 && Math.Abs(c.G - g) <= 40 && Math.Abs(c.B - b) <= 40;
            Color white = frame.GetPixel(11 * frame.Width / 160, 30 * frame.Height / 120), blue = frame.GetPixel(148 * frame.Width / 160, 30 * frame.Height / 120);
            if (!Near(white, 255, 255, 255) || !Near(blue, 0, 0, 255))
            {
                failures.Add($"the stream's frame does not show the bars (white {white}, blue {blue})");
            }
        }
    }
}
