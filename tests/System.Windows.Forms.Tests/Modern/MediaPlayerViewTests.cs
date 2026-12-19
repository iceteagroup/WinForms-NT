// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  <see cref="MediaPlayerView"/> on the headless backend: frames with each stretch mode and the letterbox, the poster,
///  the transport bar (mouse, slider drag, keyboard), auto-hide with a manual clock, touch, full screen, right to left,
///  accessibility and localization; snapshots under screenshots/media-*.png.
/// </summary>
public class MediaPlayerViewTests : HeadlessTest
{
    // 320 x 240 synthetic video: red, green and blue quarters and a gray one.
    private const string Video = "headless://video?duration=10&width=320&height=240&fps=10";

    private static readonly Color Red = Color.FromArgb(255, 255, 0, 0);
    private static readonly Color Green = Color.FromArgb(255, 0, 255, 0);
    private static readonly Color Blue = Color.FromArgb(255, 0, 0, 255);

    private sealed class Clock
    {
        public long Now = 1_000_000;
    }

    private static (Form Form, MediaPlayerView View, HeadlessMediaPlayback Media, Clock Clock) Show(Size size, string? source = Video, bool play = false, Action<MediaPlayerView>? setup = null)
    {
        HeadlessMediaPlayback media = ManualMedia();
        Clock clock = new();
        MediaPlayerView view = new() { Bounds = new Rectangle(Point.Empty, size), NTTouchInput = false };
        view.NTClock = () => clock.Now;
        view.Player.Backend = media;
        setup?.Invoke(view);
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
            ClientSize = size,
        };
        form.Controls.Add(view);
        form.Show();
        DoEvents();
        if (source is not null)
        {
            view.Source = source;
            WaitFor(() => view.Player.State != MediaPlayerState.Opening);
            if (play)
            {
                view.Play();
                Advance(media, 0.05);
            }
        }

        return (form, view, media, clock);
    }

    private static Point InWindow(Control control, Point client)
    {
        Point screen = control.PointToScreen(client);
        Point origin = control.FindForm()!.PointToScreen(Point.Empty);
        return new Point(screen.X - origin.X, screen.Y - origin.Y);
    }

    private static Point Center(Control control) => InWindow(control, new Point(control.Width / 2, control.Height / 2));

    private static void ClickCenter(Control control)
    {
        Point p = Center(control);
        HeadlessWindow window = WindowOf(control.FindForm()!);
        window.MouseMove(p.X, p.Y);
        window.Click(p.X, p.Y);
        DoEvents();
    }

    [Theory]
    [InlineData(MediaStretch.Uniform, 66, 0, 267, 200)]
    [InlineData(MediaStretch.Fill, 0, 0, 400, 200)]
    [InlineData(MediaStretch.None, 40, -20, 320, 240)]
    [InlineData(MediaStretch.UniformToFill, 0, -50, 400, 300)]
    public void Stretch_PlacesTheVideo(MediaStretch stretch, int x, int y, int width, int height)
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(400, 200), play: true, setup: v =>
        {
            v.Stretch = stretch;
            v.ShowControls = false;
            v.BackColor = Color.FromArgb(255, 20, 30, 40);
        });
        using (form)
        {
            Rectangle video = new(x, y, width, height);
            Assert.Equal(video, view.NTVideoBounds);
            Bitmap shot = Snapshot(form, "media-stretch-" + stretch.ToString().ToLowerInvariant());

            // The quarters of the frame, and the letterbox in the back color.
            Rectangle visible = Rectangle.Intersect(video, view.ClientRectangle);
            Assert.Equal(Red, shot.GetPixel(visible.Left + 4, visible.Top + 4));
            Assert.Equal(Green, shot.GetPixel(visible.Right - 5, visible.Top + 4));
            Assert.Equal(Blue, shot.GetPixel(visible.Left + 4, visible.Bottom - 5));
            if (stretch == MediaStretch.Uniform)
            {
                Assert.Equal(view.BackColor, shot.GetPixel(30, 100));
                Assert.Equal(view.BackColor, shot.GetPixel(370, 100));
            }
        }
    }

    [Fact]
    public void Poster_IsShownBeforePlayback_ThenTheVideo()
    {
        using Bitmap poster = new(40, 30);
        using (Graphics g = Graphics.FromImage(poster))
        {
            g.Clear(Color.FromArgb(255, 255, 200, 0));
        }

        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(400, 300), setup: v => v.PosterImage = poster);
        using (form)
        {
            Bitmap shot = Snapshot(form, "media-poster");
            Assert.Equal(Color.FromArgb(255, 255, 200, 0), shot.GetPixel(100, 60));

            view.Play();
            Advance(media, 0.2);
            shot = Snapshot(form, "media-playing");
            Assert.Equal(Red, shot.GetPixel(100, 60));

            // Stopped: the poster again.
            view.Stop();
            shot = Snapshot(form, "media-stopped");
            Assert.Equal(Color.FromArgb(255, 255, 200, 0), shot.GetPixel(100, 60));
        }
    }

    [Fact]
    public void TransportBar_PlayButtonAndSlider()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(480, 270));
        using (form)
        {
            MediaTransportBar bar = view.NTTransportBar;
            Assert.True(bar.Visible);
            Assert.Equal(new Rectangle(0, 230, 480, 40), bar.Bounds);
            Assert.Equal(MediaPlayerState.Paused, view.Player.State);

            ClickCenter(bar.PlayButton);
            Assert.Equal(MediaPlayerState.Playing, view.Player.State);

            // A click leaves the focus on the view (a focused part would keep the bar from hiding).
            Assert.True(view.Focused);
            Advance(media, 1);
            Snapshot(form, "media-transport");
            Assert.Equal("0:01", bar.ElapsedText);
            Assert.Equal("-0:09", bar.RemainingText);

            ClickCenter(bar.PlayButton);
            Assert.Equal(MediaPlayerState.Paused, view.Player.State);

            // Drag the seek slider from its start to three quarters.
            MediaSlider seek = bar.SeekSlider;
            HeadlessWindow window = WindowOf(form);
            Rectangle track = seek.TrackBounds;
            Point start = InWindow(seek, new Point(track.X, seek.Height / 2));
            Point quarter = InWindow(seek, new Point(track.X + (track.Width / 4), seek.Height / 2));
            Point end = InWindow(seek, new Point(track.X + (track.Width * 3 / 4), seek.Height / 2));
            window.MouseDown(start.X, start.Y);
            Assert.True(seek.Dragging);
            Assert.Equal(TimeSpan.Zero, view.Player.Position);
            window.MouseMove(quarter.X, quarter.Y);
            Assert.InRange(view.Player.Position.TotalSeconds, 2.3, 2.7);
            window.MouseMove(end.X, end.Y);
            window.MouseUp(end.X, end.Y);
            DoEvents();
            Assert.False(seek.Dragging);
            Assert.InRange(view.Player.Position.TotalSeconds, 7.3, 7.7);

            // Mute, loop and the volume slider.
            ClickCenter(bar.MuteButton);
            Assert.True(view.Player.IsMuted);
            ClickCenter(bar.MuteButton);
            Assert.False(view.Player.IsMuted);
            ClickCenter(bar.LoopButton);
            Assert.True(view.Player.Loop);
            MediaSlider volume = bar.VolumeSlider;
            Point v = InWindow(volume, new Point(volume.XOf(0.25), volume.Height / 2));
            window.Click(v.X, v.Y);
            DoEvents();
            Assert.InRange(view.Player.Volume, 0.2, 0.3);
        }
    }

    [Fact]
    public void SpeedButton_OpensTheSpeedMenu()
    {
        (Form form, MediaPlayerView view, _, _) = Show(new Size(480, 270));
        using (form)
        {
            MediaTransportBar bar = view.NTTransportBar;
            ClickCenter(bar.SpeedButton);
            ContextMenuStrip menu = Assert.IsType<ContextMenuStrip>(bar.SpeedMenu);
            Assert.True(menu.Visible);
            Assert.Equal(MediaTransportBar.Speeds.Length, menu.Items.Count);
            Assert.Equal("Normal", menu.Items[3].Text);
            Assert.True(((ToolStripMenuItem)menu.Items[3]).Checked);
            menu.Items[5].PerformClick(); // 1.5x
            DoEvents();
            Assert.Equal(1.5, view.Player.SpeedRatio);
            Assert.Equal("1.5×", MediaTransportBar.SpeedText(1.5, menu: false));
        }
    }

    [Fact]
    public void Keyboard_Shortcuts()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(480, 270));
        using (form)
        {
            HeadlessWindow window = WindowOf(form);
            view.Focus();
            DoEvents();
            Assert.True(view.Focused);
            MediaPlayer player = view.Player;

            window.KeyPress(Keys.Space, " ");
            Assert.True(player.IsPlaying);
            window.KeyPress(Keys.K, "k");
            Assert.False(player.IsPlaying);

            window.KeyPress(Keys.Right);
            Assert.Equal(TimeSpan.FromSeconds(5), player.Position);
            window.KeyPress(Keys.Left);
            Assert.Equal(TimeSpan.Zero, player.Position);
            window.KeyPress(Keys.L, "l");
            Assert.Equal(TimeSpan.FromSeconds(10), player.Position);
            window.KeyPress(Keys.J, "j");
            Assert.Equal(TimeSpan.Zero, player.Position);
            window.KeyPress(Keys.End);
            Assert.Equal(TimeSpan.FromSeconds(10), player.Position);
            window.KeyPress(Keys.Home);
            Assert.Equal(TimeSpan.Zero, player.Position);

            window.KeyPress(Keys.Up);
            Assert.Equal(0.55, player.Volume, 3);
            window.KeyPress(Keys.Down);
            window.KeyPress(Keys.Down);
            Assert.Equal(0.45, player.Volume, 3);
            window.KeyPress(Keys.M, "m");
            Assert.True(player.IsMuted);
            window.KeyPress(Keys.M, "m");
            Assert.False(player.IsMuted);

            window.KeyPress(Keys.F, "f");
            Assert.True(view.FullScreen);
            window.KeyPress(Keys.Escape);
            Assert.False(view.FullScreen);

            // On the focused seek slider, the arrows move the slider (5 s steps) and Space still plays.
            view.NTTransportBar.SeekSlider.Focus();
            DoEvents();
            window.KeyPress(Keys.Right);
            Assert.Equal(TimeSpan.FromSeconds(5), player.Position);
            window.KeyPress(Keys.Space, " ");
            Assert.True(player.IsPlaying);

            // On a focused button, Space and Enter press it.
            view.NTTransportBar.LoopButton.Focus();
            DoEvents();
            window.KeyPress(Keys.Space, " ");
            Assert.True(player.Loop);
            Assert.True(player.IsPlaying);
            window.KeyPress(Keys.Enter);
            Assert.False(player.Loop);
        }
    }

    [Fact]
    public void Controls_HideAfterTheDelayWhilePlaying()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, Clock clock) = Show(new Size(480, 270), play: true);
        using (form)
        {
            HeadlessWindow window = WindowOf(form);
            Assert.True(view.Player.IsPlaying);

            // The pointer over the video keeps them while there is activity.
            window.MouseMove(100, 100);
            DoEvents();
            Assert.True(view.ControlsVisible);
            clock.Now += 2900;
            view.UpdateControlsVisibility();
            Assert.True(view.ControlsVisible);
            clock.Now += 200;
            view.UpdateControlsVisibility();
            Assert.False(view.ControlsVisible);
            Snapshot(form, "media-controls-hidden");

            // A movement shows them again; pausing keeps them.
            window.MouseMove(110, 100);
            DoEvents();
            Assert.True(view.ControlsVisible);
            view.Pause();
            clock.Now += 10_000;
            view.UpdateControlsVisibility();
            Assert.True(view.ControlsVisible);

            // Playing again: hidden after the delay; the pointer leaving the view hides them at once.
            view.Play();
            window.MouseMove(120, 100);
            DoEvents();
            Assert.True(view.ControlsVisible);
            view.Bounds = new Rectangle(0, 0, 400, 270);
            DoEvents();
            window.MouseMove(120, 100);
            DoEvents();
            Assert.True(view.ControlsVisible);
            window.MouseMove(470, 5);
            DoEvents();
            Assert.False(view.ControlsVisible);

            // AutoHideControls off: always visible.
            view.AutoHideControls = false;
            Assert.True(view.ControlsVisible);
            view.ShowControls = false;
            Assert.False(view.ControlsVisible);
        }
    }

    [Fact]
    public void Mouse_ClickTogglesPlayback_DoubleClickTogglesFullScreen()
    {
        (Form form, MediaPlayerView view, _, _) = Show(new Size(480, 270));
        using (form)
        {
            HeadlessWindow window = WindowOf(form);
            window.Click(240, 100);
            DoEvents();
            Assert.True(view.Player.IsPlaying);
            window.Click(240, 100);
            DoEvents();
            Assert.False(view.Player.IsPlaying);
            window.DoubleClick(240, 100);
            DoEvents();
            Assert.True(view.FullScreen);
            view.FullScreen = false;
        }
    }

    [Fact]
    public void Touch_TapTogglesControls_DoubleTapSeeks()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(480, 270), play: true, setup: v => v.NTTouchInput = true);
        using (form)
        {
            HeadlessWindow window = WindowOf(form);
            view.Player.Position = TimeSpan.FromSeconds(5);
            Assert.True(view.ControlsVisible);
            window.Click(240, 100);
            DoEvents();
            Assert.False(view.ControlsVisible);
            Assert.True(view.Player.IsPlaying); // a tap does not pause
            window.Click(240, 100);
            DoEvents();
            Assert.True(view.ControlsVisible);

            window.DoubleClick(440, 100);
            DoEvents();
            Assert.InRange(view.Player.Position.TotalSeconds, 9.9, 10);
            window.DoubleClick(40, 100);
            DoEvents();
            Assert.InRange(view.Player.Position.TotalSeconds, 0, 0.1);
        }
    }

    [Fact]
    public void FullScreen_FillsTheFormAndRestores()
    {
        HeadlessMediaPlayback media = ManualMedia();
        MediaPlayerView view = new() { Bounds = new Rectangle(10, 10, 300, 200), NTTouchInput = false };
        view.Player.Backend = media;
        Panel panel = new() { Bounds = new Rectangle(20, 40, 400, 300) };
        Button other = new() { Text = "Other", Bounds = new Rectangle(330, 10, 60, 24) };
        panel.Controls.Add(view);
        panel.Controls.Add(other);
        using Form form = new() { ClientSize = new Size(640, 400), StartPosition = FormStartPosition.Manual, Location = new Point(50, 50), FormBorderStyle = FormBorderStyle.Sizable };
        form.Controls.Add(panel);
        form.Show();
        DoEvents();
        int changes = 0;
        view.FullScreenChanged += (s, e) => changes++;
        Rectangle formBounds = form.Bounds;

        view.FullScreen = true;
        DoEvents();
        Assert.Same(form, view.Parent);
        Assert.Equal(FormBorderStyle.None, form.FormBorderStyle);
        Assert.Equal(FormWindowState.Maximized, form.WindowState);
        Assert.Equal(form.ClientRectangle, view.Bounds);
        Assert.Equal(0, form.Controls.GetChildIndex(view));
        Assert.Equal(1, changes);
        Assert.Equal("Exit full screen", view.NTTransportBar.FullScreenButton.AccessibilityObject.Name);

        view.FullScreen = false;
        DoEvents();
        Assert.Same(panel, view.Parent);
        Assert.Equal(new Rectangle(10, 10, 300, 200), view.Bounds);
        Assert.Equal(FormBorderStyle.Sizable, form.FormBorderStyle);
        Assert.Equal(FormWindowState.Normal, form.WindowState);
        Assert.Equal(formBounds, form.Bounds);
        Assert.Equal(2, changes);
        Assert.Equal("Full screen", view.NTTransportBar.FullScreenButton.AccessibilityObject.Name);
    }

    [Fact]
    public void AudioOnly_ShowsTheAudioLayout()
    {
        (Form form, MediaPlayerView view, HeadlessMediaPlayback media, Clock clock) = Show(new Size(400, 160), "headless://audio?duration=4", play: true);
        using (form)
        {
            Assert.True(view.IsAudioLayout);
            Assert.False(view.Player.HasVideo);
            clock.Now += 60_000;
            view.UpdateControlsVisibility();
            Assert.True(view.ControlsVisible); // never hidden for audio
            Advance(media, 1);
            Bitmap shot = Snapshot(form, "media-audio");
            Assert.Equal(MediaPlayerView.AudioBackColor, shot.GetPixel(5, 5));
            Assert.Equal("0:01", view.NTTransportBar.ElapsedText);
        }
    }

    [Fact]
    public void Failure_ShowsTheMessage()
    {
        (Form form, MediaPlayerView view, _, _) = Show(new Size(400, 200), "headless://fail?reason=format");
        using (form)
        {
            Assert.Equal(MediaPlayerState.Failed, view.Player.State);
            Snapshot(form, "media-failed");
        }
    }

    [Fact]
    public void ExternalPlayer_IsShown()
    {
        HeadlessMediaPlayback media = ManualMedia();
        using MediaPlayer external = new() { Backend = media };
        (Form form, MediaPlayerView view, _, _) = Show(new Size(400, 300), source: null);
        using (form)
        {
            view.Player = external;
            external.Open(Video);
            WaitFor(() => external.IsOpen);
            external.Play();
            media.Advance(TimeSpan.FromSeconds(0.3));
            DoEvents();
            Assert.Same(external, view.Player);
            Assert.Equal(Video, view.Source);
            Bitmap shot = Snapshot(form, "media-external");
            Assert.Equal(Red, shot.GetPixel(60, 40));

            view.Player = null!;
            Assert.NotSame(external, view.Player);
            Assert.Null(view.Source);
        }
    }

    [Fact]
    public void RightToLeft_MirrorsTheBar()
    {
        (Form form, MediaPlayerView view, _, _) = Show(new Size(480, 270), setup: v => v.RightToLeft = RightToLeft.Yes);
        using (form)
        {
            MediaTransportBar bar = view.NTTransportBar;
            Assert.True(bar.PlayButton.Left > 400);
            Assert.True(bar.FullScreenButton.Right < 80);
            Assert.True(bar.ElapsedBounds.Left > bar.RemainingBounds.Left);

            // The slider runs from the right.
            MediaSlider seek = bar.SeekSlider;
            Assert.True(seek.XOf(0) > seek.XOf(1));
            HeadlessWindow window = WindowOf(form);
            Point p = InWindow(seek, new Point(seek.XOf(0.25), seek.Height / 2));
            window.Click(p.X, p.Y);
            DoEvents();
            Assert.InRange(view.Player.Position.TotalSeconds, 2.3, 2.7);
            Snapshot(form, "media-rtl");
        }
    }

    [Fact]
    public void Accessibility_ExposesTheTransportBar()
    {
        (Form form, MediaPlayerView view, _, _) = Show(new Size(480, 270));
        using (form)
        {
            HeadlessAccessibility bridge = WindowOf(form).Accessibility;
            PlatformAccessibilityTree tree = bridge.Activate();
            DoEvents();
            PlatformAccessibleNode Node(Control c) => tree.Nodes.Single(n => ReferenceEquals(n.Object, c.AccessibilityObject));

            MediaTransportBar bar = view.NTTransportBar;
            PlatformAccessibleNode viewNode = Node(view);
            Assert.Equal(AccessibleRole.Grouping, viewNode.Role);
            Assert.Equal("Media player", viewNode.Name);

            PlatformAccessibleNode play = Node(bar.PlayButton);
            Assert.Equal(AccessibleRole.PushButton, play.Role);
            Assert.Equal("Play", play.Name);
            Assert.True((play.Actions & PlatformAccessibleActions.Invoke) != 0);

            PlatformAccessibleNode seek = Node(bar.SeekSlider);
            Assert.Equal(AccessibleRole.Slider, seek.Role);
            Assert.Equal("Seek", seek.Name);
            Assert.Equal("0:00 of 0:10", seek.Value);
            Assert.Equal(new PlatformAccessibleRange(0, 10, 0, 5, 10), seek.Range);

            PlatformAccessibleNode mute = Node(bar.MuteButton);
            Assert.Equal(AccessibleRole.CheckButton, mute.Role);
            Assert.Equal("Mute", mute.Name);
            Assert.Equal("Volume", Node(bar.VolumeSlider).Name);
            Assert.Equal("50 %", Node(bar.VolumeSlider).Value);
            Assert.Equal(AccessibleRole.ButtonMenu, Node(bar.SpeedButton).Role);
            Assert.Equal("Loop", Node(bar.LoopButton).Name);
            Assert.Equal("Full screen", Node(bar.FullScreenButton).Name);

            // Actions through the bridge: invoke play, set the seek value.
            Assert.True(tree.Perform(play.Id, PlatformAccessibleAction.Invoke));
            DoEvents();
            Assert.True(view.Player.IsPlaying);
            Assert.Equal("Pause", Node(bar.PlayButton).Name);
            Assert.True(tree.Perform(seek.Id, PlatformAccessibleAction.SetRangeValue, value: 4));
            DoEvents();
            Assert.Equal(TimeSpan.FromSeconds(4), view.Player.Position);
            Assert.True(tree.Perform(mute.Id, PlatformAccessibleAction.Toggle));
            DoEvents();
            Assert.True(view.Player.IsMuted);
            Assert.True((Node(bar.MuteButton).States & AccessibleStates.Checked) != 0);
        }
    }

    [Fact]
    public void Texts_AreLocalized()
    {
        CultureInfo saved = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            (Form form, MediaPlayerView view, _, _) = Show(new Size(480, 270));
            using (form)
            {
                MediaTransportBar bar = view.NTTransportBar;
                Assert.Equal("Wiedergabe", bar.PlayButton.AccessibilityObject.Name);
                Assert.Equal("Vollbild", bar.FullScreenButton.AccessibilityObject.Name);
                Assert.Equal("Mediaplayer", view.AccessibilityObject.Name);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = saved;
        }
    }

    [Fact]
    public void Snapshots_InThemes()
    {
        try
        {
            foreach (string theme in new[] { "windows11-light", "windows11-dark" })
            {
                Application.SetTheme(theme);
                (Form form, MediaPlayerView view, HeadlessMediaPlayback media, _) = Show(new Size(480, 270), play: true);
                using (form)
                {
                    Advance(media, 2.5);
                    view.Pause();
                    view.NTTransportBar.SeekSlider.Focus();
                    DoEvents();
                    Snapshot(form, "media-view-" + theme);
                }

                (form, view, media, _) = Show(new Size(480, 200), "headless://audio?duration=65", play: true);
                using (form)
                {
                    Advance(media, 12);
                    Snapshot(form, "media-audio-" + theme);
                }
            }
        }
        finally
        {
            Application.ResetTheme();
        }
    }
}
