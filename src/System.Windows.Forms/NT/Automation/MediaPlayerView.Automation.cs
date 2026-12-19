// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a media player view and read from it (docs/MCP.md, "Actions", "Reading
// data"): its player's public members, as the transport bar uses them, so that the player's events are raised.
public partial class MediaPlayerView : IAutomationActions, IAutomationData
{
    private static readonly NTAutomationActions s_mediaPlayerViewActions = new(
        NTAutomationActions.Action<MediaPlayerView>("open", "Opens media: a file path or a URI (it opens asynchronously: MediaOpened or MediaFailed follows).",
            [NTAutomation.Parameter("source", typeof(string), "The file path or URI."),
             NTAutomation.Parameter("play", typeof(bool), "Play as soon as it is open.", required: false)], (v, a) =>
        {
            string source = NTAutomation.RequiredText(a, "source").Trim();
            if (Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && !uri.IsFile && uri.Scheme.Length > 1)
            {
                v.Player.Open(source);
            }
            else
            {
                string path = uri is { IsFile: true } ? uri.LocalPath : Path.GetFullPath(source, AppContext.BaseDirectory);
                if (!File.Exists(path))
                {
                    throw new NTAutomationException($"the file '{path}' does not exist");
                }

                v.Player.Open(path);
            }

            if (NTAutomation.Bool(a, "play", false))
            {
                v.Play();
            }

            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("play", "Plays (or resumes) the media.", [], (v, a) =>
        {
            v.NTAutomationMedia();
            v.Play();
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("pause", "Pauses the media.", [], (v, a) =>
        {
            v.NTAutomationMedia();
            v.Pause();
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("stop", "Stops the media (back to the start).", [], (v, a) =>
        {
            v.NTAutomationMedia();
            v.Stop();
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("seek", "Moves the playback position.", [NTAutomation.Parameter("seconds", typeof(double), "The position, in seconds from the start.")], (v, a) =>
        {
            double seconds = NTAutomation.ValuesNumber(a, "seconds");
            v.NTAutomationMedia();
            if (!v.Player.CanSeek)
            {
                throw new NTAutomationException("the media cannot seek (it is not open yet, or is a live stream)");
            }

            if (!double.IsFinite(seconds) || seconds < 0)
            {
                throw new NTAutomationException($"{seconds} is not a position (seconds from 0 to {v.Player.Duration.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)})");
            }

            v.Player.Position = TimeSpan.FromSeconds(seconds);
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("set_volume", "Sets the volume.", [NTAutomation.Parameter("volume", typeof(double), "The volume, from 0 to 1.")], (v, a) =>
        {
            double volume = NTAutomation.ValuesNumber(a, "volume");
            v.Player.Volume = volume is >= 0 and <= 1 ? volume : throw new NTAutomationException($"the volume {volume} is not from 0 to 1");
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("mute", "Mutes the audio.", [], (v, a) =>
        {
            v.Player.IsMuted = true;
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("unmute", "Unmutes the audio.", [], (v, a) =>
        {
            v.Player.IsMuted = false;
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("set_rate", "Sets the playback speed (1 is normal speed).", [NTAutomation.Parameter("rate", typeof(double), "The speed: 0.25 to 2 in the speed menu, above 0.")], (v, a) =>
        {
            double rate = NTAutomation.ValuesNumber(a, "rate");
            v.Player.SpeedRatio = double.IsFinite(rate) && rate > 0 ? rate : throw new NTAutomationException($"the speed {rate} is not above 0");
            return v.NTAutomationState();
        }),
        NTAutomationActions.Action<MediaPlayerView>("select_track", "Selects an audio, video or caption track (captions: 'off' hides them).",
            [NTAutomation.Parameter("track", typeof(object), "The track: its index among the tracks of its kind, its id, label or language; 'off' for no captions."),
             NTAutomation.Parameter("kind", typeof(string), "audio, video or captions (default: captions, else audio).", required: false)],
            (v, a) => v.NTAutomationSelectTrack(NTAutomation.Required(a, "track"), NTAutomation.Text(a, "kind"))),
        NTAutomationActions.Action<MediaPlayerView>("toggle_captions", "Shows the captions (the track shown last, else the one in the user's language) or hides them.", [], (v, a) =>
        {
            v.Player.ToggleCaptions();
            return v.NTAutomationState();
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_mediaPlayerViewActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the media player '{Name}' is disabled");
        }

        return s_mediaPlayerViewActions.Invoke(this, action, arguments);
    }

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  One row: the source, the state, the position and duration (as the transport bar shows them; with the values, in
    ///  seconds), the volume, muted, the speed, the captions shown; the tracks and the current caption cues in the details.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        MediaPlayer player = Player;
        string captions = string.Join("\n", player.CurrentCaptions.Select(c => c.Text));
        object?[] shown = [player.Source, player.State.ToString(), MediaTransportBar.FormatTime(player.Position, player.Duration),
            MediaTransportBar.FormatTime(player.Duration, player.Duration), player.Volume, player.IsMuted, player.SpeedRatio, captions];
        object?[] values = [player.Source, player.State.ToString(), Math.Round(player.Position.TotalSeconds, 3), Math.Round(player.Duration.TotalSeconds, 3),
            player.Volume, player.IsMuted, player.SpeedRatio, captions];
        var details = new Dictionary<string, object?>
        {
            ["tracks"] = NTAutomationTracks().Select(t => new Dictionary<string, object?>
            {
                ["kind"] = t.Kind,
                ["index"] = t.Index,
                ["id"] = t.Track.Id,
                ["language"] = t.Track.Language,
                ["label"] = t.Track.DisplayName,
                ["selected"] = t.Track.IsSelected,
            }).ToArray(),
            ["captions"] = player.CurrentCaptions.Select(c => new Dictionary<string, object?>
            {
                ["text"] = c.Text,
                ["start"] = Math.Round(c.Start.TotalSeconds, 3),
                ["end"] = c.End == TimeSpan.MaxValue ? null : Math.Round(c.End.TotalSeconds, 3),
            }).ToArray(),
            ["captions_track"] = player.SelectedCaptionTrack?.DisplayName,
            ["has_video"] = player.HasVideo,
            ["has_audio"] = player.HasAudio,
            ["can_seek"] = player.CanSeek,
            ["loop"] = player.Loop,
            ["full_screen"] = FullScreen,
        };
        if (player.LastError is { } error)
        {
            details["error"] = error.Message;
        }

        return NTAutomation.ValuesPage("media", ["Source", "State", "Position", "Duration", "Volume", "Muted", "Rate", "Captions"], [shown], [values], offset, limit, options, details);
    }

    private IEnumerable<(string Kind, int Index, MediaTrack Track)> NTAutomationTracks()
        => Player.AudioTracks.Select((t, i) => ("audio", i, t))
            .Concat(Player.VideoTracks.Select((t, i) => ("video", i, t)))
            .Concat(Player.Captions.Select((t, i) => ("captions", i, (MediaTrack)t)));

    private void NTAutomationMedia()
    {
        if (Player.Source is null && Player.SourceStream is null)
        {
            throw new NTAutomationException("no media is open (open one first)");
        }
    }

    private Dictionary<string, object?> NTAutomationState() => new()
    {
        ["state"] = Player.State.ToString(),
        ["position"] = Math.Round(Player.Position.TotalSeconds, 3),
        ["duration"] = Math.Round(Player.Duration.TotalSeconds, 3),
        ["volume"] = Player.Volume,
        ["muted"] = Player.IsMuted,
        ["rate"] = Player.SpeedRatio,
        ["captions"] = Player.SelectedCaptionTrack?.DisplayName,
    };

    private Dictionary<string, object?> NTAutomationSelectTrack(object track, string? kind)
    {
        string wanted = Convert.ToString(track, CultureInfo.InvariantCulture) ?? "";
        kind = kind?.Trim().ToLowerInvariant() switch
        {
            null or "" => Player.Captions.Count > 0 || wanted.ToLowerInvariant() is "off" or "none" ? "captions" : "audio",
            "audio" => "audio",
            "video" => "video",
            "captions" or "caption" or "subtitles" or "text" => "captions",
            var other => throw new NTAutomationException($"unknown kind of track '{other}' (audio, video, captions)"),
        };
        if (kind == "captions" && wanted.ToLowerInvariant() is "off" or "none")
        {
            Player.SelectedCaptionTrack = null;
            return NTAutomationState();
        }

        List<MediaTrack> tracks = [.. NTAutomationTracks().Where(t => t.Kind == kind).Select(t => t.Track)];
        if (tracks.Count == 0)
        {
            throw new NTAutomationException($"the media has no {kind} tracks");
        }

        MediaTrack chosen = tracks.FirstOrDefault(t => t.Id == wanted)
            ?? tracks.FirstOrDefault(t => string.Equals(t.Label, wanted, StringComparison.OrdinalIgnoreCase) || t.DisplayName.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            ?? tracks.FirstOrDefault(t => t.Language is { } language && MediaPlayer.LanguageMatches(language, wanted))
            ?? (int.TryParse(wanted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index)
                ? index >= 0 && index < tracks.Count ? tracks[index] : throw new NTAutomationException($"index {index} is out of range ({tracks.Count} {kind} tracks)")
                : throw new NTAutomationException($"no {kind} track '{wanted}' ({string.Join(", ", tracks.Select(t => t.DisplayName))})"));
        chosen.IsSelected = true;
        Dictionary<string, object?> result = NTAutomationState();
        result["selected"] = new Dictionary<string, object?> { ["kind"] = kind, ["id"] = chosen.Id, ["label"] = chosen.DisplayName, ["selected"] = chosen.IsSelected };
        return result;
    }
}
