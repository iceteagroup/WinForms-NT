// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;

namespace Gallery;

/// <summary>
///  Audio and video (docs/MEDIA.md): a <see cref="MediaPlayerView"/> playing the generated SMPTE bars clip (WebM on
///  Linux, MP4 elsewhere), a second view with the audio layout playing a tone, and the events of the players.
/// </summary>
internal sealed class MediaDemo : Form
{
    private readonly Label _status = new();
    private readonly ListBox _log = new();

    public MediaDemo()
    {
        Text = "Media player";
        ClientSize = new Size(760, 560);
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(8);

        VideoView = new MediaPlayerView { Dock = DockStyle.Fill, Loop = true, AccessibleName = "Color bars video" };
        AudioView = new MediaPlayerView { Dock = DockStyle.Bottom, Height = 120, AccessibleName = "Tone" };

        FlowLayoutPanel toolbar = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true };
        ComboBox clip = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
        clip.Items.AddRange(["bars.webm", "bars.mp4", "bars-subtitles.mkv", "tone.wav"]);
        clip.SelectedItem = DefaultClip;
        clip.SelectedIndexChanged += (s, e) => VideoView.Source = Clip((string)clip.SelectedItem!);
        ComboBox stretch = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        stretch.Items.AddRange([.. Enum.GetNames<MediaStretch>()]);
        stretch.SelectedItem = nameof(MediaStretch.Uniform);
        stretch.SelectedIndexChanged += (s, e) => VideoView.Stretch = Enum.Parse<MediaStretch>((string)stretch.SelectedItem!);
        Button open = new() { Text = "Open file...", AutoSize = true };
        open.Click += async (s, e) =>
        {
            using OpenFileDialog dialog = new() { Filter = "Media|*.mp4;*.m4v;*.mov;*.webm;*.mkv;*.ogv;*.mp3;*.wav;*.ogg;*.flac;*.m4a|All files|*.*" };
            if (await dialog.ShowDialogAsync(this) == DialogResult.OK)
            {
                VideoView.Source = dialog.FileName;
                VideoView.Play();
            }
        };
        toolbar.Controls.AddRange([new Label { Text = "Clip:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, clip, new Label { Text = "Stretch:", AutoSize = true, Margin = new Padding(9, 8, 3, 3) }, stretch, open]);

        _status.Dock = DockStyle.Bottom;
        _status.Height = 22;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        _log.Dock = DockStyle.Right;
        _log.Width = 220;
        _log.IntegralHeight = false;

        Watch(VideoView.Player, "video");
        Watch(AudioView.Player, "audio");
        Controls.Add(VideoView);
        Controls.Add(_log);
        Controls.Add(AudioView);
        Controls.Add(toolbar);
        Controls.Add(_status);

        Load += (s, e) =>
        {
            VideoView.Source = Clip(DefaultClip);
            AudioView.Source = Clip("tone.wav");
            UpdateStatus();
        };
    }

    /// <summary>The video view (the media smoke test checks its picture).</summary>
    internal MediaPlayerView VideoView { get; }

    internal MediaPlayerView AudioView { get; }

    /// <summary>The clip of this platform: WebM where GStreamer may lack the H.264 decoder (gstreamer1.0-libav), MP4 elsewhere.</summary>
    internal static string DefaultClip => OperatingSystem.IsLinux() || OperatingSystem.IsFreeBSD() ? "bars.webm" : "bars.mp4";

    internal static string Clip(string name) => Path.Combine(AppContext.BaseDirectory, "Media", name);

    private void Watch(MediaPlayer player, string name)
    {
        player.MediaOpened += (s, e) => Log($"{name}: opened, {player.NaturalVideoWidth}x{player.NaturalVideoHeight}, {player.Duration.TotalSeconds:0.0} s, audio {player.HasAudio}");
        player.MediaFailed += (s, e) => Log($"{name}: failed: {e.ErrorException.Message}");
        player.MediaEnded += (s, e) => Log($"{name}: ended");
        player.TracksChanged += (s, e) => Log($"{name}: {player.Captions.Count} caption track(s){(player.SelectedCaptionTrack is { } t ? ", showing " + t.DisplayName : string.Empty)}");
        player.ScriptCommand += (s, e) => Log($"{name}: {e.ParameterType}: {e.ParameterValue}");
        player.MediaCommand += (s, e) => Log($"{name}: system media controls: {e.Command}");
        player.MetadataChanged += (s, e) => Log($"{name}: metadata: {player.Metadata}");
        player.StateChanged += (s, e) =>
        {
            Log($"{name}: {player.State}");
            UpdateStatus();
        };
    }

    private void Log(string text)
    {
        _log.Items.Add(text);
        _log.TopIndex = Math.Max(0, _log.Items.Count - 1);
        Console.WriteLine("Media demo: " + text);
    }

    private void UpdateStatus()
        => _status.Text = $"Backend: {VideoView.Player.BackendName ?? PlatformMediaPlayback.Current.Name} — video {VideoView.Player.State}, audio {AudioView.Player.State}. Space plays, arrows seek, M mutes, C captions, F full screen.";
}
