// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using System.Windows.Forms.Platform.Linux;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  The system's media controls (docs/MEDIA.md, System media controls) and <see cref="MediaPlayer.Metadata"/>: the
///  sessions and states through the headless recorder, the commands back; MPRIS on a private D-Bus session bus driven
///  with gdbus and busctl (Linux).
/// </summary>
public class MediaSystemControlsTests : HeadlessTest
{
    private const string Song = "headless://audio?duration=3&title=Bars&artist=WinForms-NT&album=Test%20clips&artwork=1";

    private static (MediaPlayer Player, HeadlessMediaPlayback Media, HeadlessSystemMediaControls Controls) Create(bool systemControls = true)
    {
        HeadlessMediaPlayback media = ManualMedia();
        HeadlessSystemMediaControls controls = new();
        MediaPlayer player = new() { Backend = media, NTSystemMediaControls = controls, SystemMediaControls = systemControls };
        return (player, media, controls);
    }

    [Fact]
    public void Metadata_ComesFromTheMedia_AndWhatIsSet()
    {
        (MediaPlayer player, _, _) = Create(systemControls: false);
        using (player)
        {
            int changes = 0;
            player.MetadataChanged += (s, e) => changes++;
            player.Open(Song);
            WaitFor(() => player.IsOpen);
            Assert.True(changes > 0);
            MediaMetadata metadata = player.Metadata;
            Assert.Equal("Bars", metadata.Title);
            Assert.Equal("WinForms-NT", metadata.Artist);
            Assert.Equal("Test clips", metadata.Album);
            Bitmap artwork = Assert.IsAssignableFrom<Bitmap>(metadata.Artwork);
            Assert.Equal(16, artwork.Width);
            Assert.Equal(Color.FromArgb(255, 255, 0, 0), artwork.GetPixel(2, 2));

            // What the application sets wins, field by field.
            changes = 0;
            player.Metadata = new MediaMetadata { Title = "My title" };
            Assert.Equal(1, changes);
            Assert.Equal("My title", player.Metadata.Title);
            Assert.Equal("WinForms-NT", player.Metadata.Artist);
            player.Metadata = null;
            Assert.Equal("Bars", player.Metadata.Title);

            // Without metadata in the media: the file name.
            player.Open("headless://video?duration=1");
            WaitFor(() => player.IsOpen);
            Assert.Equal("video", player.Metadata.Title);
            Assert.Null(player.Metadata.Artist);
        }
    }

    [Fact]
    public void Session_FollowsThePlayer()
    {
        (MediaPlayer player, HeadlessMediaPlayback media, HeadlessSystemMediaControls controls) = Create();
        using (player)
        {
            Assert.Empty(controls.Sessions);
            player.CanGoNext = true;
            player.Open(Song);
            HeadlessMediaSession session = Assert.Single(controls.Sessions);
            WaitFor(() => player.IsOpen);
            Assert.Same(session, controls.Current);
            PlatformMediaSessionState state = session.State!;
            Assert.Equal(PlatformMediaPlaybackStatus.Paused, state.Status);
            Assert.Equal("Bars", state.Title);
            Assert.Equal("WinForms-NT", state.Artist);
            Assert.Equal("Test clips", state.Album);
            Assert.Equal(HeadlessMediaPlayback.ArtworkPng(), state.Artwork);
            Assert.Equal(TimeSpan.FromSeconds(3), state.Duration);
            Assert.False(state.IsVideo);
            Assert.True(state.CanSeek);
            Assert.True(state.CanGoNext);
            Assert.False(state.CanGoPrevious);

            player.Play();
            Assert.Equal(PlatformMediaPlaybackStatus.Playing, session.State!.Status);
            Assert.Equal(1, session.State.Rate);
            Advance(media, 1);
            player.SpeedRatio = 2;
            Assert.Equal(2, session.State!.Rate);
            Assert.Equal(TimeSpan.FromSeconds(1), session.State.Position);

            player.Position = TimeSpan.FromSeconds(2);
            Assert.Equal(TimeSpan.FromSeconds(2), session.State!.Position);
            player.Pause();
            Assert.Equal(PlatformMediaPlaybackStatus.Paused, session.State!.Status);
            Assert.Equal(0, session.State.Rate);
            player.Metadata = new MediaMetadata { Title = "Renamed" };
            Assert.Equal("Renamed", session.State!.Title);

            // Closing ends the session; off: no session.
            player.Close();
            Assert.True(session.IsDisposed);
            Assert.Empty(controls.Sessions);
            player.SystemMediaControls = false;
            player.Open(Song);
            WaitFor(() => player.IsOpen);
            Assert.Empty(controls.Sessions);
            player.SystemMediaControls = true;
            Assert.Single(controls.Sessions);
        }
    }

    [Fact]
    public void Commands_ActOnThePlayer_UnlessHandled()
    {
        (MediaPlayer player, _, HeadlessSystemMediaControls controls) = Create();
        using (player)
        {
            player.Open(Song);
            WaitFor(() => player.IsOpen);
            HeadlessMediaSession session = Assert.Single(controls.Sessions);
            List<string> commands = [];
            player.MediaCommand += (s, e) =>
            {
                commands.Add($"{e.Command}:{e.Position.TotalSeconds}");
                e.Handled = e.Command == MediaCommand.Stop;
            };

            session.Send(PlatformMediaCommand.Play);
            WaitFor(() => player.IsPlaying);
            session.Send(PlatformMediaCommand.TogglePlayPause);
            WaitFor(() => !player.IsPlaying);
            session.Send(PlatformMediaCommand.SeekTo, TimeSpan.FromSeconds(2));
            WaitFor(() => player.Position == TimeSpan.FromSeconds(2));
            session.Send(PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(-0.5));
            WaitFor(() => player.Position == TimeSpan.FromSeconds(1.5));
            session.Send(PlatformMediaCommand.Next);
            session.Send(PlatformMediaCommand.Stop); // handled: the player does not stop
            session.Send(PlatformMediaCommand.Pause);
            WaitFor(() => commands.Count == 7);
            Assert.Equal(["Play:0", "TogglePlayPause:0", "Seek:2", "Seek:1.5", "Next:0", "Stop:0", "Pause:0"], commands);
            Assert.Equal(TimeSpan.FromSeconds(1.5), player.Position);
            Assert.NotEqual(MediaPlayerState.Stopped, player.State);
        }
    }

    [Fact]
    public void View_OwnPlayerShowsInTheSystemControls()
    {
        HeadlessSystemMediaControls controls = (HeadlessSystemMediaControls)((HeadlessPlatform)NTPlatform.Current).SystemMediaControls!;
        MediaPlayerView view = new() { Bounds = new Rectangle(0, 0, 320, 180) };
        view.Player.Backend = ManualMedia();
        using Form form = new() { ClientSize = new Size(320, 180) };
        form.Controls.Add(view);
        form.Show();
        Assert.True(view.Player.SystemMediaControls);
        Assert.False(new MediaPlayer().SystemMediaControls);
        view.Source = "headless://video?duration=2";
        WaitFor(() => view.Player.IsOpen);
        HeadlessMediaSession session = Assert.Single(controls.Sessions, s => !s.IsDisposed && s.State?.Title == "video");
        Assert.Same(form.NTOwnWindow!.Window, session.Window);
        Assert.True(session.State!.IsVideo);
        form.Close();
        view.Dispose();
        Assert.True(session.IsDisposed);
    }

    // -----------------------------------------------------------------------------------------------------------------
    // MPRIS (Linux): a private session bus, the player's MPRIS object, gdbus and busctl as the desktop would use them
    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>A test that needs dbus-daemon and gdbus (Linux).</summary>
    public sealed class MprisFactAttribute : FactAttribute
    {
        public MprisFactAttribute()
        {
            if (!OperatingSystem.IsLinux())
            {
                Skip = "MPRIS is the media control interface of Linux desktops.";
            }
            else if (Which("dbus-daemon") is null || Which("gdbus") is null)
            {
                Skip = "dbus-daemon and gdbus are needed.";
            }
        }
    }

    private static string? Which(string tool)
    {
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin").Split(':'))
        {
            string path = Path.Combine(directory, tool);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static string Run(string tool, params string[] arguments)
    {
        ProcessStartInfo info = new(Which(tool)!) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(10000);
        return output.Trim();
    }

    [MprisFact]
    public void Mpris_OnAPrivateSessionBus()
    {
        using Process bus = Process.Start(new ProcessStartInfo(Which("dbus-daemon")!, "--session --nofork --print-address=1") { RedirectStandardOutput = true })!;
        try
        {
            string address = bus.StandardOutput.ReadLine()!.Trim();
            HeadlessMediaPlayback media = ManualMedia();
            using MediaPlayer player = new() { Backend = media, NTSystemMediaControls = new MprisSystemMediaControls(address), SystemMediaControls = true, CanGoNext = true };
            player.Open(Song);
            WaitFor(() => player.IsOpen);
            MprisSession session = Assert.IsType<MprisSession>(player.NTSession);
            Assert.StartsWith("org.mpris.MediaPlayer2.", session.BusName, StringComparison.Ordinal);

            string[] Call(string method, params string[] args) =>
                ["call", "--address", address, "--dest", session.BusName, "--object-path", MprisSession.Path, "--method", method, .. args];
            string Get(string @interface, string property) => Run("gdbus", Call("org.freedesktop.DBus.Properties.Get", @interface, property));

            // The bus lists the player; its properties.
            Assert.Contains(session.BusName, Run("gdbus", "call", "--address", address, "--dest", "org.freedesktop.DBus", "--object-path", "/org/freedesktop/DBus", "--method", "org.freedesktop.DBus.ListNames"));
            Assert.Equal("(<'Paused'>,)", Get(MprisSession.PlayerInterface, "PlaybackStatus"));
            string metadata = Get(MprisSession.PlayerInterface, "Metadata");
            Assert.Contains("'xesam:title': <'Bars'>", metadata);
            Assert.Contains("'xesam:artist': <['WinForms-NT']>", metadata);
            Assert.Contains("'xesam:album': <'Test clips'>", metadata);
            Assert.Contains("'mpris:length': <int64 3000000>", metadata);
            Assert.Contains("'mpris:artUrl': <'file:///", metadata);
            Assert.Contains("(<true>,)", Get(MprisSession.PlayerInterface, "CanGoNext"));
            Assert.Contains("(<false>,)", Get(MprisSession.PlayerInterface, "CanGoPrevious"));
            Assert.Contains("Identity", Run("gdbus", Call("org.freedesktop.DBus.Properties.GetAll", MprisSession.RootInterface)));

            // Commands from the bus drive the player.
            Assert.Equal("()", Run("gdbus", Call("org.mpris.MediaPlayer2.Player.PlayPause")));
            WaitFor(() => player.IsPlaying);
            Assert.Equal("(<'Playing'>,)", Get(MprisSession.PlayerInterface, "PlaybackStatus"));
            Assert.Equal("(<1.0>,)", Get(MprisSession.PlayerInterface, "Rate"));
            Run("gdbus", Call("org.mpris.MediaPlayer2.Player.Pause"));
            WaitFor(() => !player.IsPlaying);
            Run("gdbus", Call("org.mpris.MediaPlayer2.Player.SetPosition", "/org/winformsnt/track/1", "2000000"));
            WaitFor(() => player.Position == TimeSpan.FromSeconds(2));
            Assert.Equal("(<int64 2000000>,)", Get(MprisSession.PlayerInterface, "Position"));
            Run("gdbus", Call("org.mpris.MediaPlayer2.Player.Seek", "--", "-500000"));
            WaitFor(() => player.Position == TimeSpan.FromSeconds(1.5));
            bool next = false;
            player.MediaCommand += (s, e) => next |= e.Command == MediaCommand.Next;
            Run("gdbus", Call("org.mpris.MediaPlayer2.Player.Next"));
            WaitFor(() => next);
            Run("gdbus", Call("org.mpris.MediaPlayer2.Player.Play"));
            WaitFor(() => player.IsPlaying);

            // busctl walks and introspects the object.
            if (Which("busctl") is not null)
            {
                string introspection = Run("busctl", "--address=" + address, "introspect", session.BusName, MprisSession.Path);
                Assert.Contains("org.mpris.MediaPlayer2.Player", introspection);
                Assert.Contains(".PlayPause", introspection);
                Assert.Contains("\"Playing\"", introspection);
                Assert.Contains("/org/mpris/MediaPlayer2", Run("busctl", "--address=" + address, "tree", session.BusName));
            }

            // Closing the media releases the name.
            player.Close();
            WaitFor(() => !Run("gdbus", "call", "--address", address, "--dest", "org.freedesktop.DBus", "--object-path", "/org/freedesktop/DBus", "--method", "org.freedesktop.DBus.ListNames").Contains(session.BusName, StringComparison.Ordinal), 5000);
        }
        finally
        {
            bus.Kill();
        }
    }
}
