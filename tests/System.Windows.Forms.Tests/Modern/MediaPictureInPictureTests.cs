// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  <see cref="MediaPlayerView.PictureInPicture"/> (docs/MEDIA.md, Picture in picture): the desktop mini form (enter,
///  the placeholder, the way back by the button, Escape, a double click, closing either form, full screen, a drag), the
///  window mode of Android through a fake platform, and the media framework's mode through a fake backend.
/// </summary>
public class MediaPictureInPictureTests : HeadlessTest
{
    private const string Video = "headless://video?duration=10&width=320&height=180&fps=10";

    private static readonly Color Red = Color.FromArgb(255, 255, 0, 0);

    private static (Form Form, MediaPlayerView View, HeadlessMediaPlayback Media) Show(string source = Video, IPlatformMediaPlayback? backend = null)
    {
        HeadlessMediaPlayback media = ManualMedia();
        MediaPlayerView view = new() { Bounds = new Rectangle(0, 0, 480, 270), NTTouchInput = false, NTDesktop = true };
        view.Player.Backend = backend ?? media;
        Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), ClientSize = new Size(480, 270) };
        form.Controls.Add(view);
        form.Show();
        view.Source = source;
        WaitFor(() => view.Player.IsOpen);
        view.Play();
        Advance(media, 0.2);
        return (form, view, media);
    }

    [Fact]
    public void MiniForm_ShowsTheVideoOnTop_AndTheViewSaysSo()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media) = Show();
        using (form)
        {
            Assert.True(view.IsPictureInPictureSupported);
            Assert.True(view.NTTransportBar.PictureInPictureButton.Visible);
            Assert.Equal("Picture in picture", view.NTTransportBar.PictureInPictureButton.AccessibilityObject.Name);
            int changes = 0;
            view.PictureInPictureChanged += (s, e) => changes++;

            view.NTTransportBar.PictureInPictureButton.AccessibilityObject.DoDefaultAction();
            DoEvents();
            Assert.True(view.PictureInPicture);
            Assert.Equal(1, changes);
            Assert.Equal(MediaPlayerView.PictureInPictureMode.MiniForm, view.NTPictureInPictureMode);
            Form mini = Assert.IsType<Form>(view.NTPictureInPictureForm);
            Assert.True(mini.Visible);
            Assert.True(mini.TopMost);
            Assert.False(mini.ShowInTaskbar);
            Assert.Equal(FormBorderStyle.None, mini.FormBorderStyle);
            Rectangle area = Screen.FromControl(form).WorkingArea;
            Assert.True(mini.Right <= area.Right && mini.Bottom <= area.Bottom && mini.Right > area.Right - 64 && mini.Bottom > area.Bottom - 64, $"{mini.Bounds} in {area}");
            Assert.InRange(mini.ClientSize.Width - (16 * mini.ClientSize.Height / 9), -2, 2);

            // The same player, still playing; the mini view shows the video, the view a message.
            MediaPlayerView inner = Assert.IsType<MediaPlayerView>(Assert.Single(mini.Controls.Cast<Control>()));
            Assert.Same(view.Player, inner.Player);
            Assert.True(view.Player.IsPlaying);
            Advance(media, 0.2);
            Bitmap miniShot = Snapshot(mini, "media-pip-mini");
            Assert.Equal(Red, miniShot.GetPixel(10, 10));
            Bitmap shot = Snapshot(form, "media-pip-placeholder");
            Assert.NotEqual(Red, shot.GetPixel(60, 60));
            Assert.False(inner.NTTransportBar.FullScreenButton.Visible);
            Assert.Equal("Exit picture in picture", inner.NTTransportBar.PictureInPictureButton.AccessibilityObject.Name);

            // Back by the mini view's button: the form goes, the view shows the video, playback goes on.
            inner.NTTransportBar.PictureInPictureButton.AccessibilityObject.DoDefaultAction();
            DoEvents();
            Assert.False(view.PictureInPicture);
            Assert.Equal(2, changes);
            Assert.True(mini.IsDisposed);
            Assert.Null(view.NTPictureInPictureForm);
            Assert.True(view.Player.IsPlaying);
            Advance(media, 0.2);
            Assert.Equal(Red, Snapshot(form, "media-pip-back").GetPixel(60, 60));
        }
    }

    [Fact]
    public void MiniForm_ClosesByEscape_DoubleClick_ItsCloseAndTheOwner()
    {
        (Form form, MediaPlayerView view, _) = Show();
        using (form)
        {
            // Escape in the mini view.
            view.PictureInPicture = true;
            Form mini = view.NTPictureInPictureForm!;
            MediaPlayerView inner = (MediaPlayerView)mini.Controls[0];
            Assert.True(inner.HandleShortcut(Keys.Escape));
            Assert.False(view.PictureInPicture);

            // A double click on the mini video.
            view.PictureInPicture = true;
            mini = view.NTPictureInPictureForm!;
            HeadlessWindow window = WindowOf(mini);
            window.DoubleClick(mini.ClientSize.Width / 2, 20);
            DoEvents();
            Assert.False(view.PictureInPicture);

            // Closing the mini form.
            view.PictureInPicture = true;
            mini = view.NTPictureInPictureForm!;
            mini.Close();
            DoEvents();
            Assert.False(view.PictureInPicture);

            // Full screen leaves picture in picture.
            view.PictureInPicture = true;
            view.FullScreen = true;
            Assert.False(view.PictureInPicture);
            Assert.True(view.FullScreen);
            view.FullScreen = false;

            // Closing the owner form closes the mini form.
            view.PictureInPicture = true;
            mini = view.NTPictureInPictureForm!;
            form.Close();
            DoEvents();
            Assert.True(mini.IsDisposed);
        }
    }

    [Fact]
    public void MiniForm_IsDraggedByItsVideo()
    {
        (Form form, MediaPlayerView view, _) = Show();
        using (form)
        {
            view.PictureInPicture = true;
            Form mini = view.NTPictureInPictureForm!;
            Point start = mini.Location;
            HeadlessWindow window = WindowOf(mini);
            bool playing = view.Player.IsPlaying;
            // The pointer moves on the screen; the window follows it, so its coordinates in the window stay put.
            void At(int screenX, int screenY, Action<int, int> action)
            {
                action(screenX - mini.Location.X, screenY - mini.Location.Y);
                DoEvents();
            }

            Point grab = new(start.X + 40, start.Y + 20);
            At(grab.X, grab.Y, (x, y) => window.MouseMove(x, y));
            At(grab.X, grab.Y, (x, y) => window.MouseDown(x, y));
            At(grab.X - 30, grab.Y - 15, (x, y) => window.MouseMove(x, y));
            At(grab.X - 50, grab.Y - 25, (x, y) => window.MouseMove(x, y));
            At(grab.X - 50, grab.Y - 25, (x, y) => window.MouseUp(x, y));
            Assert.Equal(new Point(start.X - 50, start.Y - 25), mini.Location);

            // The drag was not a click: playback did not toggle.
            Assert.Equal(playing, view.Player.IsPlaying);
            view.PictureInPicture = false;
        }
    }

    [Fact]
    public void AudioOnly_HasNoPictureInPicture_AndClosingTheMediaEndsIt()
    {
        (Form form, MediaPlayerView view, _) = Show("headless://audio?duration=3");
        using (form)
        {
            Assert.False(view.NTTransportBar.PictureInPictureButton.Visible);
            view.PictureInPicture = true;
            Assert.False(view.PictureInPicture);

            view.Source = Video;
            WaitFor(() => view.Player.IsOpen);
            view.PictureInPicture = true;
            Assert.True(view.PictureInPicture);
            Form mini = view.NTPictureInPictureForm!;
            view.Player.Close();
            Assert.False(view.PictureInPicture);
            Assert.True(mini.IsDisposed);
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The window mode (Android) through a fake platform
    // -----------------------------------------------------------------------------------------------------------------

    private sealed class FakeWindowPictureInPicture : IPlatformPictureInPicture
    {
        public bool IsSupported => true;

        public bool IsActive { get; private set; }

        public Size? Ratio { get; private set; }

        public event Action<bool>? Changed;

        public bool Enter(Size aspectRatio)
        {
            Ratio = aspectRatio;
            IsActive = true;
            return true;
        }

        public void Leave()
        {
            IsActive = false;
            Changed?.Invoke(false);
        }
    }

    [Fact]
    public void WindowMode_TheViewFillsTheWindowWithoutItsBar()
    {
        HeadlessPlatform platform = (HeadlessPlatform)NTPlatform.Current;
        FakeWindowPictureInPicture fake = new();
        platform.PictureInPicture = fake;
        try
        {
            Panel panel = new() { Bounds = new Rectangle(0, 0, 600, 400) };
            (Form form, MediaPlayerView view, _) = Show();
            using (form)
            {
                form.ClientSize = new Size(600, 400);
                form.Controls.Remove(view);
                panel.Controls.Add(view);
                form.Controls.Add(panel);
                view.Bounds = new Rectangle(10, 10, 320, 180);
                DoEvents();

                view.PictureInPicture = true;
                Assert.Equal(MediaPlayerView.PictureInPictureMode.Window, view.NTPictureInPictureMode);
                Assert.Equal(new Size(320, 180), fake.Ratio);
                Assert.Same(form, view.Parent);
                Assert.Equal(form.ClientRectangle, view.Bounds);
                Assert.Equal(0, form.Controls.GetChildIndex(view));
                Assert.False(view.ControlsVisible);

                // The window shrinks to the picture-in-picture size: the view follows.
                form.ClientSize = new Size(240, 135);
                DoEvents();
                Assert.Equal(new Rectangle(0, 0, 240, 135), view.Bounds);

                // The user leaves picture in picture (the system's window back to full size): the view goes back.
                fake.Leave();
                Assert.False(view.PictureInPicture);
                Assert.Same(panel, view.Parent);
                Assert.Equal(new Rectangle(10, 10, 320, 180), view.Bounds);
                Assert.True(view.ShowControls);
            }
        }
        finally
        {
            platform.PictureInPicture = null;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The media framework's mode (AVKit) through a fake backend
    // -----------------------------------------------------------------------------------------------------------------

    private sealed class NativeBackend(HeadlessMediaPlayback inner) : IPlatformMediaPlayback
    {
        public Player? Last { get; private set; }

        public string Name => "NativePip";

        public IPlatformMediaPlayer CreatePlayer(IPlatformMediaPlayerClient client) => Last = new Player(inner.CreatePlayer(client), client);

        public sealed class Player(IPlatformMediaPlayer inner, IPlatformMediaPlayerClient client) : IPlatformMediaPlayer
        {
            public bool Started { get; private set; }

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

            public bool IsPictureInPictureSupported => true;

            public bool StartPictureInPicture(IPlatformWindow? window)
            {
                Started = true;
                client.OnPictureInPictureChanged(true);
                return true;
            }

            public void StopPictureInPicture() => client.OnPictureInPictureChanged(false);

            /// <summary>The user closes the system's window.</summary>
            public void UserClosed() => client.OnPictureInPictureChanged(false);

            public void Open(Uri source) => inner.Open(source);

            public void Close() => inner.Close();

            public void Dispose() => inner.Dispose();
        }
    }

    [Fact]
    public void NativeMode_FollowsTheFramework()
    {
        HeadlessMediaPlayback media = ManualMedia();
        NativeBackend backend = new(media);
        (Form form, MediaPlayerView view, _) = Show(Video, backend);
        using (form)
        {
            view.PictureInPicture = true;
            Assert.True(backend.Last!.Started);
            Assert.Equal(MediaPlayerView.PictureInPictureMode.Native, view.NTPictureInPictureMode);
            Assert.Null(view.NTPictureInPictureForm);

            // The user closes the system's window: the view follows.
            backend.Last.UserClosed();
            DoEvents();
            Assert.False(view.PictureInPicture);

            view.PictureInPicture = true;
            view.PictureInPicture = false;
            Assert.Equal(MediaPlayerView.PictureInPictureMode.None, view.NTPictureInPictureMode);
        }
    }
}
