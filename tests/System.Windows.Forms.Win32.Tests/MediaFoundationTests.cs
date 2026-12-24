// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>
///  The Media Foundation backend (docs/MEDIA.md) on the committed clip samples/Media/bars.mp4 (generated SMPTE color
///  bars, H.264 + AAC, 160 x 120, 2 s): open, metadata, the first frame's bars, playback to the end, seeking, a missing
///  file. Runs on Windows (CI windows-latest); the selection test runs everywhere.
/// </summary>
public class MediaFoundationTests
{
    private static string Clip(string name) => Path.Combine(AppContext.BaseDirectory, "Media", name);

    private sealed class Client : IPlatformMediaPlayerClient
    {
        public readonly ConcurrentQueue<string> Events = new();
        public volatile int Frames;
        public string? Failure;

        public void OnOpened() => Events.Enqueue("opened");

        public void OnFailed(PlatformMediaFailure failure, string message)
        {
            Failure = failure + ": " + message;
            Events.Enqueue("failed:" + failure);
        }

        public void OnEnded() => Events.Enqueue("ended");

        public void OnBufferingStarted() => Events.Enqueue("buffering");

        public void OnBufferingEnded() => Events.Enqueue("buffered");

        public void OnScriptCommand(string parameterType, string parameterValue) => Events.Enqueue("script");

        public void OnNewFrame() => Frames++;
    }

    private static void WaitFor(Func<bool> condition, string what, int timeoutMs = 20000)
    {
        long end = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < end, "Timed out waiting for " + what + ".");
            Thread.Sleep(10);
        }
    }

    private static Color Pixel(PlatformVideoFrame frame, int x, int y)
    {
        int i = ((y * frame.Width) + x) * 4;
        return Color.FromArgb(frame.Pixels[i + 3], frame.Pixels[i + 2], frame.Pixels[i + 1], frame.Pixels[i]);
    }

    private static bool Near(Color color, int r, int g, int b, int tolerance = 30)
        => Math.Abs(color.R - r) <= tolerance && Math.Abs(color.G - g) <= tolerance && Math.Abs(color.B - b) <= tolerance;

    [WindowsFact]
    public void Mp4_OpensPlaysAndDecodesTheColorBars()
    {
        IPlatformMediaPlayback media = new MediaFoundationMediaPlayback();
        Assert.Equal("MediaFoundation", media.Name);
        Client client = new();
        using IPlatformMediaPlayer player = media.CreatePlayer(client);
        player.Open(new Uri(Clip("bars.mp4")));
        WaitFor(() => client.Events.Contains("opened") || client.Failure is not null, "the media to open");
        Assert.True(client.Failure is null, client.Failure);
        Assert.Equal(160, player.NaturalWidth);
        Assert.Equal(120, player.NaturalHeight);
        Assert.True(player.HasVideo);
        Assert.True(player.HasAudio);
        Assert.InRange(player.Duration!.Value.TotalSeconds, 1.85, 2.15);

        WaitFor(() => player.CurrentFrame is { } f && Pixel(f, 148, 30) is { B: > 120, R: < 80 }, "the first frame");
        PlatformVideoFrame frame = player.CurrentFrame!;
        Assert.Equal(160, frame.Width);
        Assert.True(Near(Pixel(frame, 11, 30), 255, 255, 255), "white: " + Pixel(frame, 11, 30));
        Assert.True(Near(Pixel(frame, 34, 30), 255, 255, 0), "yellow: " + Pixel(frame, 34, 30));
        Assert.True(Near(Pixel(frame, 80, 30), 0, 255, 0), "green: " + Pixel(frame, 80, 30));
        Assert.True(Near(Pixel(frame, 148, 30), 0, 0, 255), "blue: " + Pixel(frame, 148, 30));
        SaveFrame(frame, "media-mediafoundation-mp4-bars.png");

        player.Rate = 1;
        WaitFor(() => player.Position > TimeSpan.FromSeconds(0.3), "playback");
        WaitFor(() => client.Events.Contains("ended"), "the end");
        Assert.True(client.Frames > 2, $"{client.Frames} frames");

        player.Rate = 0;
        player.Position = TimeSpan.FromSeconds(1);
        WaitFor(() => Math.Abs(player.Position.TotalSeconds - 1) < 0.15, "the seek");
    }

    [WindowsFact]
    public void MissingFile_Fails()
    {
        Client client = new();
        using IPlatformMediaPlayer player = new MediaFoundationMediaPlayback().CreatePlayer(client);
        player.Open(new Uri(Clip("missing.mp4")));
        WaitFor(() => client.Failure is not null, "the failure");
        Assert.StartsWith("NotFound", client.Failure);
    }

    [Fact]
    public void Platform_OffersMediaFoundation()
    {
        IPlatformMediaPlayback? media = PlatformMediaPlayback.Create("MediaFoundation");
        Assert.NotNull(media);
        Assert.Equal("MediaFoundation", media!.Name);
    }

    [Fact]
    public void WinRTGuids_OfTheSystemMediaTransportControlsHandlers()
    {
        // The IIDs of windows.media.h (TypedEventHandler<SystemMediaTransportControls, ButtonPressedEventArgs>) and of
        // IIterable<String>, from WinRT's parameterized interface algorithm.
        Assert.Equal(new Guid("0557e996-7b23-5bae-aa81-ea0d671143a4"), SmtcSession.ButtonPressedHandlerIid);
        Assert.Equal(new Guid("44e34f15-bdc0-50a7-ace4-39e91fb753f1"), SmtcSession.PositionRequestedHandlerIid);
        Assert.Equal(new Guid("e2fcc7c1-3bfc-5a0b-b2b0-72e769d1cb7e"), WinRTGuid.Parameterized("pinterface({faa585ea-6214-4217-afda-7f46de5869b3};string)"));
    }

    [WindowsFact]
    public void SystemMediaTransportControls_SessionOfAWindow()
        => NativeReferenceTests.RunOnSta(_ =>
        {
            // A real window: GetForWindow, the display updater, the handlers; then an update and the disposal.
            using Form form = new() { ShowInTaskbar = false, Text = "SMTC" };
            form.Show();
            IPlatformWindow window = form.NTOwnWindow!.Window;
            IPlatformMediaSession session = new Win32SystemMediaControls().CreateSession(new SessionClient(), window);
            session.Update(new PlatformMediaSessionState
            {
                Status = PlatformMediaPlaybackStatus.Playing,
                Title = "Bars",
                Artist = "WinForms-NT",
                Duration = TimeSpan.FromSeconds(2),
                Rate = 1,
                CanSeek = true,
                Timestamp = Environment.TickCount64,
            });
            session.Dispose();
        });

    private sealed class SessionClient : IPlatformMediaSessionClient
    {
        public void OnCommand(PlatformMediaCommand command, TimeSpan position)
        {
        }
    }

    private static void SaveFrame(PlatformVideoFrame frame, string name)
    {
        using Bitmap bitmap = new(frame.Width, frame.Height);
        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                bitmap.SetPixel(x, y, Pixel(frame, x, y));
            }
        }

        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, name), System.Drawing.Imaging.ImageFormat.Png);
    }
}
