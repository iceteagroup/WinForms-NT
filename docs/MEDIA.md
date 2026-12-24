# Audio and video

WinForms-NT plays audio and video with two types of `System.Windows.Forms`: **`MediaPlayer`**, a non-visual component
(in the toolbox like `Timer`), and **`MediaPlayerView`**, a control that shows a player's video with a transport bar.
The operating system decodes (its own media framework and codecs); WinForms-NT draws the decoded frames itself, so the
video is an ordinary part of the window: controls can be drawn over it, it scrolls, it is clipped, it appears in
`DrawToBitmap` and in screenshots of the headless platform.

The platform layer is ported from WPF-NT (`WpfNt.Platform.Media`, same company, MIT): the interfaces, the headless fake
and the Media Foundation, GStreamer, AVFoundation and Android backends.

![MediaPlayerView on Linux (X11 backend, GStreamer)](images/media/linux-x11-gallery.png)

## MediaPlayer

```csharp
var player = new MediaPlayer { AutoPlay = true, Loop = true };
player.MediaOpened += (s, e) => Console.WriteLine($"{player.NaturalVideoWidth}x{player.NaturalVideoHeight}, {player.Duration}");
player.MediaFailed += (s, e) => MessageBox.Show(e.ErrorException.Message);
player.Source = "Media/intro.mp4";          // a file path (relative: to the application directory) or a URI
```

| Member | |
|---|---|
| `Source` (string), `Open(string)`, `Open(Uri)`, `Close()`, `SourceUri` | Opens a file path or a `file`/`http`/`https` URI (asynchronous: `MediaOpened` or `MediaFailed` follows); `null` closes |
| `Open(Stream, contentType)`, `SourceStream` | Opens media from a stream: see [Streams](#streams) |
| `Play()`, `Pause()`, `Stop()`, `TogglePlayPause()` | `Play` before the media is open plays it as soon as it is; `Play` after the end restarts; `Stop` goes back to the start |
| `Position` (seekable, clamped), `SeekBy(TimeSpan)`, `Duration`, `NaturalDuration` (`null` when unknown), `CanSeek`, `CanPause` | |
| `Volume` (0–1, default 0.5), `IsMuted`, `Balance` (-1–1), `SpeedRatio` (0.0625–16), `Loop`, `AutoPlay`, `ScrubbingEnabled` | |
| `HasAudio`, `HasVideo`, `NaturalVideoWidth`, `NaturalVideoHeight` | Known after `MediaOpened` |
| `IsBuffering`, `BufferingProgress`, `DownloadProgress` | Network media: `DownloadProgress` is the end of the loaded ranges over the duration (the seek slider shows it), `BufferingProgress` the loaded time ahead of the position (1 when playback can go on) |
| `State` (`Closed`, `Opening`, `Paused`, `Playing`, `Stopped`, `Ended`, `Failed`), `IsPlaying`, `IsOpen`, `LastError`, `BackendName` | |
| `GetCurrentFrame()` | A copy of the current frame (32 bpp `Bitmap`, the caller disposes it) |
| `DrawFrame(Graphics, Rectangle)` | Draws the current frame stretched to the rectangle (in a `Paint` handler, on `FrameAvailable`) |
| `Backend` | The backend of this player (default: `PlatformMediaPlayback.Current`) |
| `PositionChangedInterval` | Milliseconds between `PositionChanged` events while playing (default 250) |
| `Captions` (= `CaptionTracks`), `SelectedCaptionTrack`, `CurrentCaptions`, `ToggleCaptions()`, `AddCaptions(...)`, `RemoveCaptions`, `AutoLoadCaptions` | Subtitles and captions: see [Captions](#captions) |
| `AudioTracks`, `VideoTracks`, `SelectedAudioTrack` | The streams of the media: see [Tracks](#tracks) |
| `SystemMediaControls`, `Metadata`, `CanGoNext`, `CanGoPrevious`, `MediaCommand` | The system's media controls and what they show: see [System media controls](#system-media-controls) |
| Events | `MediaOpened`, `MediaEnded` (also at each loop), `MediaFailed` (`ErrorException`), `BufferingStarted`, `BufferingEnded`, `PositionChanged` (throttled; at once on seek, stop, end), `StateChanged`, `ScriptCommand` (`ParameterType`, `ParameterValue`: markers, and `"caption"` with the text of each cue of the shown captions while playing), `FrameAvailable`, `SourceChanged`, `SettingsChanged`, `CaptionsChanged`, `TracksChanged`, `MetadataChanged`, `MediaCommand` |

The events are raised on the UI thread: the backends report on threads of their own and the player posts to the UI
thread's queue (a player created on another thread uses that thread's `SynchronizationContext`). New-frame notifications
are coalesced (one pending at a time). `MediaFailed`'s exception tells what went wrong: `FileNotFoundException` (not
found), `NotSupportedException` (an unsupported format or codec, or no media framework), `IOException` (a download
failed), `InvalidOperationException` (other). In the designer (`DesignMode`) nothing is opened.

## Streams

```csharp
using Stream stream = assembly.GetManifestResourceStream("App.intro.mp4")!;
player.Open(stream, "video/mp4");      // the content type is optional: the format is found from the bytes
```

`Open(Stream, contentType)` plays media from a stream. A **seekable** stream is read by the backend while the media
plays, from the stream's position at the call, through `PlatformMediaStream` (reads at an offset, serialized, from
the backend's threads):

| Backend | How |
|---|---|
| GStreamer | playbin with the URI `appsrc://`; its `source-setup` signal configures the `appsrc` in random-access mode (`stream-type` 2, the size), `need-data` pushes buffers read at the current offset, `seek-data` moves it; typefind finds the container |
| Media Foundation | a COM `IStream` made by hand (read-only, seekable, `Stat` gives the size) wrapped by `MFCreateMFByteStreamOnStream`, its MIME type set as `MF_BYTESTREAM_CONTENT_TYPE`, opened with `IMFMediaEngineEx::SetSourceFromByteStream` (the URL names the extension) |
| AVFoundation | an `AVURLAsset` with the URL scheme `winforms-nt-stream:`; its `AVAssetResourceLoader` delegate answers the content information (UTI, length, byte ranges supported) and each data request from the stream (256 KB at a time) |
| Android | `setDataSource(MediaDataSource)` (API 23+; earlier versions use the temporary file) |
| Headless | the whole stream is read into a buffer; a stream whose text is a `headless:` URI is described by it |

A stream that **cannot seek** (a network or decompression stream), or a backend that reads no streams, goes through a
**temporary file**: the stream is copied on a thread pool thread (`MediaOpened` follows once the copy is done and the
media opened), named with the extension of the content type or of the format found in its first bytes (MP4, QuickTime,
WebM/Matroska, Ogg, FLAC, WAV, AVI, MP3, AIFF), and deleted when the media closes, other media opens or the player is
disposed (on Windows, a file the backend still holds is deleted when the process exits). The stream belongs to the
caller: keep it open while the media is open, dispose it afterwards. `Source` and `SourceUri` are `null` for stream
media; `Source = null` closes it.

## Captions

```csharp
player.Source = "movie.mp4";                               // movie.vtt, movie.de.srt... next to it are loaded too
MediaCaptionTrack en = player.AddCaptions("https://example.com/movie.en.vtt", "en", "English");
en.IsSelected = true;                                      // or player.SelectedCaptionTrack = en; null hides them
player.CaptionsChanged += (s, e) => Debug.WriteLine(string.Join(" / ", player.CurrentCaptions.Select(c => c.Text)));
```

- **Sources.** Sidecar WebVTT (`.vtt`) and SubRip (`.srt`) files, parsed by WinForms-NT itself (`MediaCaptionParser`):
  `AddCaptions(path or Uri, language, label)` (a file is read at once; `http`/`https` are downloaded, the track's
  `IsLoading` is set meanwhile), `AddCaptions(Stream, format, ...)`, `AddCaptions(IEnumerable<MediaCaptionCue>, ...)`.
  With `AutoLoadCaptions` (default on), opening `movie.mp4` loads `movie.vtt`, `movie.srt`, `movie.<language>.vtt`
  and `movie.<language>.<anything>.srt` from its folder (`movie.pt-BR.srt` is Portuguese; `sdh`, `cc` or `hi` in the
  name make it a `Captions` track). The **text streams of the media** are tracks too (`IsEmbedded`), where the backend
  exposes them (table below): their cues arrive while the media plays. Tracks are removed when other media opens.
- **Selection.** No track shows by default. `MediaTrack.IsSelected`, `SelectedCaptionTrack`, `ToggleCaptions()` (the
  track shown last, else the one in the user interface language, else the first), the CC button and the C key. Once the
  user shows captions, the next media shows a track in the same language by itself.
- **Parsing** is lenient as players are: CR/LF/CRLF, a byte order mark (UTF-8/16) or none (UTF-8, else Latin-1),
  hours left out, a comma or a dot before the milliseconds, missing blank lines, SRT files without cue numbers, cues
  ending before they start (dropped), WebVTT `NOTE`, `STYLE` and `REGION` blocks (skipped), the cue settings
  (`line` as a number or a percentage with its alignment, `position`, `size`, `align`, `vertical`, `region`), the tags
  `<b>`, `<i>`, `<u>` (styled runs, `MediaCaptionCue.Runs`), `<v>`, `<c>`, `<lang>`, `<ruby>`/`<rt>`, timestamps and
  SRT `<font>` (removed), the entities, and SRT `{\anN}` positions (top and middle rows).
- **Rendering** (`MediaPlayerView`): white text in a box of black at 75 % behind each line (the platforms' default
  caption style), a line of 1/19 of the video's height (`CaptionScale` multiplies it), centered at the bottom inside 5 %
  margins, above the transport bar while it shows; cues with settings are placed by them (line, position, size,
  alignment; vertical cues are drawn horizontally at their place). Theme colors `MediaPlayerView.CaptionFore` and
  `MediaPlayerView.CaptionBack`, or `CaptionForeColor`, `CaptionBackColor` (`Transparent`: no box) and `CaptionFont` on
  the view.
- **Script commands.** While playing, each cue of the shown track raises `ScriptCommand` with the type `"caption"` and
  the cue text, as WPF raises caption markers; markers of the media keep their own types.

![Cues placed by their settings (line, position, size, alignment) and auto-placed cues stacked at the bottom](images/media/media-captions.png)

| Backend | Embedded text streams |
|---|---|
| GStreamer | playbin's text streams (Matroska/WebM, MP4 `tx3g`, Ogg Kate, external `suburi`) go to an `appsink` (`text-sink`) instead of the overlay: Pango markup with the buffer times; languages and titles from `get-text-tags`; `current-text` selects (a flushing seek to the position resends the new stream's cues) |
| Media Foundation | `IMFTimedText` (the Media Engine's `MF_MEDIA_ENGINE_TIMEDTEXT` service) with in-band text enabled: its text tracks, `SelectTrack`, the lines of each active cue (`IMFTimedTextNotify::Cue`) |
| AVFoundation | the legible media selection group (`selectMediaOption:inMediaSelectionGroup:`, automatic selection criteria off) and an `AVPlayerItemLegibleOutput` whose delegate receives the attributed strings (player rendering suppressed) |
| Android | `getTrackInfo` (timed text and subtitle tracks), `selectTrack`/`deselectTrack`, `OnTimedTextListener` (3GPP/MP4 timed text) and, from API 28, `OnSubtitleDataListener` (WebVTT and other subtitle tracks with their times) |
| Headless | `text=en:English,de` and `cues=0@0.5@1.5@Hello;...` in the URI (first text stream selected by default, like playbin) |

## Tracks

`AudioTracks`, `VideoTracks` and `CaptionTracks` list the streams of the media, as `MediaTrack`s (`Kind`, `Id`,
`Language`, `Label`, `DisplayName`, `IsSelected`); `MediaTrackCollection<T>.Selected` gives the selected one.
Setting `IsSelected` selects: an audio or video track replaces the one that plays (unselecting is ignored: one always
plays), a caption track shows (unselecting hides the captions). `TracksChanged` follows every change. With several
audio tracks, the view's CC button opens a menu with an "Audio" section listing them. On GStreamer, an audio track selected while paused
is selected at once (`IsSelected`) and plays from the next `Play` (playbin cannot switch its audio while paused and seek
afterwards).

| Backend | Audio and video tracks |
|---|---|
| GStreamer | `n-audio`/`n-video`, `current-audio`/`current-video`, languages and titles from `get-audio-tags`/`get-video-tags` |
| Media Foundation | the streams of `IMFMediaEngineEx` (`GetNumberOfStreams`, `GetStreamAttribute`: major type, `MF_SD_LANGUAGE`, `MF_SD_STREAM_NAME`), `SetStreamSelection` and `ApplyStreamSelections` |
| AVFoundation | the options of the audible media selection group (`extendedLanguageTag`, `displayName`, `selectMediaOption:inMediaSelectionGroup:`); video: the item's video tracks, one enabled |
| Android | `getTrackInfo` (language), `getSelectedTrack`, `selectTrack` |
| Headless | `audiotracks=en:Main,fr:Commentary` and `videotracks=:Front,:Side` in the URI |

## System media controls

```csharp
player.SystemMediaControls = true;                       // on by default for a MediaPlayerView's own player
player.Metadata = new MediaMetadata { Title = "Intro", Artist = "Contoso", Artwork = Image.FromFile("cover.png") };
player.CanGoNext = true;
player.MediaCommand += (s, e) => { if (e.Command == MediaCommand.Next) PlayNext(); };
```

With `SystemMediaControls` (off for a bare `MediaPlayer`, on for the own player of a `MediaPlayerView`), the open
media shows in the system's media controls, which send their commands back: the media keys and the media overlay of
Windows, Now Playing and the remote commands of macOS and iOS (Control Center, lock screen, AirPods, the Touch Bar),
MPRIS on Linux desktops (GNOME Shell, KDE Plasma, playerctl, the desktop's media keys), a media session with its
notification on Android (lock screen, Bluetooth and headset buttons, the quick settings). The state follows the player:
playing, paused or stopped, the position (with the rate, so that the system moves it on), the duration, seeking,
pause, next and previous enabled (`CanGoNext`, `CanGoPrevious`). `MediaCommand` (`Command`: `Play`, `Pause`,
`TogglePlayPause`, `Stop`, `Next`, `Previous`, `Seek` with `Position`) is raised on the UI thread for each command;
unless the handler sets `Handled`, play, pause, stop and seek act on the player (next and previous are the
application's). Closing the media or turning the property off removes the entry.

`Metadata` (`MediaMetadata`: `Title`, `Artist`, `Album`, `Artwork` image) is what is set, field by field, over what
the backend reads from the media (`MetadataChanged`), with the file name as the title otherwise; setting `null` goes
back to the media's. What is set stays until it is set again (for the next media too).

| Platform | System media controls | Metadata read from the media |
|---|---|---|
| Windows (Win32 backend) | `SystemMediaTransportControls` of the player's window (`ISystemMediaTransportControlsInterop::GetForWindow`): playback status, play/pause/stop/next/previous/fast forward/rewind enabled, the display updater (music: title, artist, album; video: title, subtitle), the thumbnail (`SHCreateMemStream`, `CreateRandomAccessStreamOverStream`, `RandomAccessStreamReference.CreateFromStream`), the timeline and rate (`ISystemMediaTransportControls2`), `ButtonPressed` and `PlaybackPositionChangeRequested` handlers. WinRT through raw COM vtables (HSTRINGs, `RoGetActivationFactory`, handlers made by hand whose IIDs are computed with WinRT's parameterized-interface algorithm), no CsWinRT. The window is the view's form (a bare player: the active form) | not read (set `Metadata`) |
| macOS, iOS | `MPNowPlayingInfoCenter` (title, artist, album, cover through `MPMediaItemArtwork` with a request handler block made by hand, duration, elapsed time, rate, media type; `playbackState` on macOS) and `MPRemoteCommandCenter` (play, pause, toggle, stop, next, previous, change position, skip forward/backward; enabled per state). One per process: the session updated last while playing is shown and takes the commands | `commonMetadata` of the asset (title, artist, album name, artwork) |
| Linux (Wayland, X11 and SDL3 backends) | MPRIS 2 over WinForms-NT's D-Bus client: a bus name `org.mpris.MediaPlayer2.<app>.instance<pid>` per session with `org.mpris.MediaPlayer2` and `org.mpris.MediaPlayer2.Player` (Play, Pause, PlayPause, Stop, Next, Previous, Seek, SetPosition; PlaybackStatus, Metadata with `mpris:artUrl` to a temporary file, Position, Rate, Volume, Can*), `PropertiesChanged`, `Seeked`, introspection. Without a session bus: none | global tags; for audio-only media the audio stream's tags (ID3, Vorbis comments, MP4: title, artist, album, cover) |
| Android | a `MediaSession` per player (playback state and actions, metadata with the cover bitmap, callbacks) and a `MediaStyle` notification (previous, play/pause, next; its buttons through the `WinFormsMediaButtonReceiver` broadcast receiver); the notification permission is requested on Android 13+ | `MediaMetadataRetriever` for local files and streams (title, artist, album, embedded picture) |
| Headless | `HeadlessSystemMediaControls`: records the sessions and their states (`HeadlessMediaSession.History`) and sends commands (`Send`) | `title`, `artist`, `album`, `artwork=1` in the URI |
| SDL3 on Windows and macOS | none (the SDL3 backend gives no native window to the system's controls) | as the media backend |

## MediaPlayerView

```csharp
var view = new MediaPlayerView { Dock = DockStyle.Fill, Source = "Media/intro.mp4", AutoPlay = true };
view.PosterImage = Image.FromFile("Media/intro.png");
view.Player.MediaEnded += (s, e) => view.FullScreen = false;
```

- **Player.** The view has a player of its own; `Player` shows another one (`null` goes back to the own one). `Source`,
  `AutoPlay`, `Loop`, `Play()`, `Pause()`, `Stop()` forward to `Player`.
- **Picture.** `Stretch`: `None` (natural size, centered), `Fill`, `Uniform` (default; letterboxed with `BackColor`,
  black by default), `UniformToFill` (cropped). `PosterImage` is shown before playback starts, after `Stop` and for
  audio-only media; without a poster the first frame is shown before playback. "Loading…" while opening or buffering,
  a message when the media failed, a large play button over paused video.
- **Audio layout.** Media without video show the poster (or a music note and the file name) above the transport bar,
  in the theme's colors (`MediaPlayerView.AudioBack`, `MediaPlayerView.AudioFore`); the bar never hides.
- **Transport bar** (`ShowControls`, default on): play/pause, the elapsed time, a seek slider (with the downloaded
  part for network media), the remaining time, mute and a volume slider, the captions button (CC, when the media has
  captions: a toggle for one track, a menu with "Off" and the tracks otherwise), the speed menu (0.25× to 2×), loop,
  full screen. Narrow views drop the volume slider, then the speed, the loop, the captions, the times and the full
  screen button. The
  played parts use the theme's accent (`MediaPlayerView.Accent`).
- **Auto-hide** (`AutoHideControls`, `AutoHideDelay`, default 3 s): while video plays, the bar hides when the pointer
  rests for the delay or leaves the view; it shows again on a movement, a key, a tap, while it has the focus, while a
  slider is dragged, and whenever playback is paused. `ControlsVisible` tells whether it is shown.
- **Keyboard:** Space or K play/pause, Left/Right seek 5 s (J/L 10 s), Up/Down volume, M mute, C captions, F full screen, Escape
  leaves full screen, Home/End; the media keys. On a focused slider the arrows, Page Up/Down, Home and End move the
  slider; on a focused button Space and Enter press it. Tab moves through the parts.
- **Mouse:** a click on the video plays/pauses, a double click toggles full screen; sliders are dragged.
- **Touch** (no mouse, `SystemInformation.MousePresent` false): a tap shows or hides the bar, a double tap on the left or
  right third seeks back or forward 10 s (the middle plays/pauses); the sliders are dragged by the finger.
- **Picture in picture** (`PictureInPicture`, `TogglePictureInPicture()`, `IsPictureInPictureSupported`,
  `PictureInPictureChanged`, the PiP button of the bar for video): see [Picture in picture](#picture-in-picture).
- **Full screen** (`FullScreen`, `ToggleFullScreen()`, `FullScreenChanged`): the view moves to its form (on top of the
  other controls, filling the client area) and the form becomes borderless and maximized; leaving restores the view's
  parent, z-order, bounds, dock and anchor and the form's border, state and bounds.
- **Right to left:** the bar is mirrored (play button on the right, sliders filling from the right, the double-tap
  sides swapped).
- **Accessibility:** the parts are child controls with accessible objects: the view is a `Grouping` named "Media player"
  (or its `AccessibleName`), play/pause a `PushButton` named after what it does ("Play"/"Pause"), mute and loop
  `CheckButton`s (checked state), the speed a `ButtonMenu`, full screen a `PushButton`, the seek and volume sliders
  `Slider`s with a value text ("0:05 of 0:30", "50 %") and a range (seconds; percent) that screen readers can set
  (`SetRangeValue`). They go through the platform accessibility bridges like any control.
- **Localization:** the texts are `NTMediaPlayer_*` resource strings (docs/LOCALIZATION.md), machine translated in the 13
  languages (to review).

![MediaPlayerView, windows11-light](images/media/media-view-windows11-light.png)
![MediaPlayerView, windows11-dark](images/media/media-view-windows11-dark.png)
![Audio layout](images/media/media-audio-windows11-light.png)
![Right to left](images/media/media-rtl.png)

## Picture in picture

`MediaPlayerView.PictureInPicture = true` (or the PiP button of the transport bar, shown for video where
`IsPictureInPictureSupported`) plays the video in a small window on top of the others; the view shows "This video is
playing in picture in picture" and keeps its transport bar. Full screen leaves picture in picture first; closing the
media, the view or its form ends it. Three modes, the first available:

| Mode | Where | How |
|---|---|---|
| The media framework's window | macOS, iOS (AVKit; `AVPictureInPictureController.isPictureInPictureSupported`) | an `AVPlayerLayer` of the player (2 x 2 points in the form's view) and an `AVPictureInPictureController`; the start waits until it is possible (retried for 3 s); its delegate reports the start and the stop (the user closing the system's window ends it in the view too). iOS apps need the `audio` background mode (`UIBackgroundModes`, as in the Gallery's Info.plist) |
| The application's window | Android 8+ (`IPlatform.PictureInPicture`) | `Activity.enterPictureInPictureMode` with the video's aspect ratio (clamped to 1:2.39–2.39:1); the view fills the form and hides its bar while the activity is small, and goes back when it leaves picture in picture (`WinFormsActivity.OnPictureInPictureModeChanged`). The activity must declare `SupportsPictureInPicture = true` (the Gallery's does) |
| A mini form | Windows, Linux, macOS without AVKit's, the headless platform | a borderless, always-on-top form outside the taskbar (360 x 16:9 at 100 %, at the bottom right of the working area) with a `MediaPlayerView` of the same player: its own transport bar (no full screen; its PiP button, Escape and a double click go back), dragged by its video, closed with its owner |

![The view while its video plays in picture in picture](images/media/media-pip-placeholder.png)
![The mini form](images/media/media-pip-mini.png)

## Frames

The video goes through the CPU (the renderer is software; no GPU path):

1. The system decodes (hardware decoders where it uses them) and converts to BGRA: GStreamer's `videoconvert` into an
   `appsink` (`video/x-raw,format=BGRA`), Media Foundation's `TransferVideoFrame` into a WIC bitmap, AVFoundation's
   `AVPlayerItemVideoOutput` (`kCVPixelFormatType_32BGRA`), Android's `ImageReader` (YUV 4:2:0, converted by
   WinForms-NT with BT.601).
2. The backend copies the frame into a buffer of its `PlatformVideoFramePool`: pinned arrays (the pinned object
   heap), reused once they are neither the current frame nor the one the player holds for drawing (4 per player).
   GStreamer's BGRA rows are block copies (one copy when the strides match); Media Foundation's `CopyPixels` writes
   into the buffer directly; Media Foundation and AVFoundation set the alpha bytes with vector instructions
   (`PlatformVideoFramePool.SetOpaque`); Android converts YUV into the buffer.
3. `MediaPlayer` draws a pooled frame through a `Bitmap` over the same memory (System.Drawing.Managed's
   `Bitmap(width, height, stride, format, scan0)` reads the pixels where they are), made once per buffer, and holds
   the frame while it is drawn (`PlatformVideoFramePool.Hold`). `GetCurrentFrame()` still returns a copy.
4. `MediaPlayerView` scales the bitmap into the window (`DrawImage`, bilinear).

Before, every frame was a new array (8 MB at 1080p: a large object heap allocation per frame), an alpha loop per
pixel, then a `LockBits` copy into the player's bitmap. Measurements (Linux x64 container, .NET 10):

| Frame path, per frame | 640 x 360 | 1280 x 720 | 1920 x 1080 |
|---|---|---|---|
| Before: new array, per-pixel alpha loop, `LockBits` copy | 0.35 ms, 900 KB allocated | 1.89 ms, 3.6 MB | 5.69 ms, 8.1 MB |
| Now, BGRx source (alpha set with vectors) | 0.09 ms, 0 | 0.53 ms, 0 | 1.00 ms, 0 |
| Now, BGRA source (GStreamer: block copy only) | 0.06 ms, 0 | 0.27 ms, 0 | 0.68 ms, 0 |

(`MediaFramePathTests.Measure_OldAndNewFramePath`, Release, 240 frames with padded source rows:
`WINFORMS_NT_MEDIA_BENCH=1 dotnet test -c Release --filter Measure_OldAndNewFramePath`; 50 garbage collections
before, none now.) End to end with GStreamer, a generated VP8 clip of 5 s at 30 fps played to its end and drawn as the
view does (scaled to 960 x 540), process CPU time per frame (decoding included; Debug builds,
`WINFORMS_NT_MEDIA_BENCH_CLIP=<clip>`):

| Clip | Before | Now |
|---|---|---|
| 1280 x 720 | 15.1 ms CPU, 3.6 MB allocated, 37 GCs | 11.1 ms CPU, 53 KB allocated, 1 GC |
| 1920 x 1080 | 25.6 ms CPU, 8.4 MB allocated, 38 GCs | 13.7 ms CPU, 113 KB allocated, 1 GC |

What is left is the system's own conversion to BGRA, one copy out of the decoder's buffer (GStreamer's sample, the WIC
bitmap, the pixel buffer: they are recycled by their frameworks), and the scaled draw. A zero-copy path (decoded
textures composed by the GPU) needs a GPU renderer, which WinForms-NT does not have.

## Platform layer

`System.Windows.Forms.Platform` (controls assembly, no native code):

| Type | Purpose |
|---|---|
| `IPlatformMediaPlayback` | A backend: `Name`, `CreatePlayer(client)` (WPF-NT's `IPlatformMedia`: renamed, `IPlatformMedia` being the picker module of `Device.Media`) |
| `IPlatformMediaPlayer` | Open (an absolute URI), close, rate (0 pauses), position (seek), duration, volume, balance, scrubbing, audio/video streams, natural size, buffering and download progress, `CanPause`, the current `PlatformVideoFrame` |
| `IPlatformMediaPlayerClient` | Notifications, on any thread: opened, failed (`PlatformMediaFailure` and a message), ended, buffering started/ended, script command, new frame |
| `PlatformVideoFrame` | 32-bit BGRA pixels (opaque), width, height, presentation time, sequence number |
| `IPlatformMediaPlayer` (default members) | `Tracks`/`SelectTrack`, `CanOpenStream`/`OpenStream(PlatformMediaStream)`, `Metadata`, `IsPictureInPictureSupported`/`StartPictureInPicture`/`StopPictureInPicture`; the client's `OnTracksChanged`, `OnTimedText`, `OnMetadataChanged`, `OnPictureInPictureChanged` |
| `IPlatformSystemMediaControls`, `IPlatformMediaSession`, `PlatformMediaSessionState` | The system's media controls (`IPlatform.SystemMediaControls`) |
| `IPlatformPictureInPicture` | The window's picture-in-picture mode (`IPlatform.PictureInPicture`, Android) |
| `IPlatform.MediaPlayback` | The platform's backend (a default interface member returning `null`) |
| `PlatformMediaPlayback` | Selection: `Use(backend)`; else `WINFORMS_NT_MEDIA` (`MediaFoundation`, `GStreamer`, `AVFoundation`, `Headless`, `None`); else `IPlatform.MediaPlayback`; else `SystemDefault` (the operating system's backend from the backend assemblies deployed with the application). `Create(name)` makes one by name |
| `UnavailableMediaPlayback`, `UnavailableMediaPlayer` | Every open fails with a message (no backend, `WINFORMS_NT_MEDIA=None`, a framework that is missing) |
| `Headless.HeadlessMediaPlayback` | The headless platform's deterministic fake (default `HeadlessPlatform.MediaPlayback`) |

The native backends live in the backend assemblies, found by reflection when named (like the web view hosts):

| Platform | Backend (assembly) | Video frames | Audio | Notes |
|---|---|---|---|---|
| Windows (Win32 backend; SDL3 on Windows through `SystemDefault`) | Media Foundation's Media Engine (`IMFMediaEngine` in frame-server mode), `MediaFoundationMediaPlayback` in System.Windows.Forms.Win32 | `TransferVideoFrame` into a WIC bitmap (BGRA) | the engine's (default audio endpoint) | COM through hand-written vtables (function pointers) on a multithreaded-apartment thread per player: no built-in COM interop, trimming- and NativeAOT-safe. Balance through `IMFMediaEngineEx`. Buffering: the engine's buffering events, progress from `GetBuffered` (an `IMFMediaTimeRange`, read every 250 ms for network media) |
| Linux, FreeBSD (Wayland, X11 and SDL3 backends) | GStreamer 1.x `playbin`, `GStreamerMediaPlayback` in `src/Shared/Linux/Media` (compiled into the three backends) | `appsink` with BGRx caps (square pixels) | `autoaudiosink` (`WINFORMS_NT_GST_AUDIO_SINK` names another, such as `fakesink`); balance through `audiopanorama` | Loaded at run time with `NativeLibrary`; only non-variadic GLib/GStreamer functions through function pointers. Without GStreamer, opening fails with a message naming the packages to install. When the default audio output cannot be opened (no sound server or device: containers, CI), the pipeline is reopened with a silent, clock-synchronized sink, so video still plays |
| macOS (AppKit backend), iOS | AVFoundation (`AVPlayer`, `AVPlayerItemVideoOutput`), `AVFoundationMediaPlayback` in `src/Shared/Apple` (compiled into System.Windows.Forms.Mac and System.Windows.Forms.iOS) | BGRA `CVPixelBuffer`s | `AVPlayer`'s; on iOS the audio session category is set to playback | Objective-C runtime calls (`objc_msgSend` with exact signatures) on a polling thread per player: no bindings. Balance: AVPlayer has no pan, so an `MTAudioProcessingTap` (MediaToolbox) on each audio track (`AVMutableAudioMixInputParameters.audioTapProcessor`, an `AVMutableAudioMix` on the item) scales the left and right channels (float 32 or 16-bit samples, interleaved or not), attached when the balance first leaves the center; taps do not apply to HTTP Live Streaming. Buffering: `loadedTimeRanges`, `playbackLikelyToKeepUp`, `playbackBufferEmpty` and `timeControlStatus` |
| Android | `android.media.MediaPlayer`, `AndroidMediaPlayback` in System.Windows.Forms.Android | decoded into an `ImageReader` (YUV 4:2:0), converted to BGRA (BT.601) | `MediaPlayer`'s; balance as left/right volumes | Callbacks on a `HandlerThread`; speed through `PlaybackParams` (API 23+) |
| Headless | `HeadlessMediaPlayback` | synthetic: red, green and blue quarters and a gray quarter whose shade tells the frame (`HeadlessMediaPlayback.FrameShade`) | none | Deterministic; `ManualClock` and `Advance` move time by hand. URIs `headless://video?duration=2&width=320&height=240&fps=10&audio=1`, `headless://audio?duration=1`, `headless://fail?reason=notfound\|format\|download\|other`, `markers=0.5:caption:Hello;1:url:x` (script commands), `buffering=1`. Existing files open with the defaults (audio only for audio extensions); missing files fail |

## Formats

The system's codecs decide:

- **Windows (Media Foundation):** MP4/M4V/MOV (H.264, H.265 with the HEVC extension, AAC), MP3, WAV, WMA/WMV, ASF;
  WebM/VP9 and Ogg/Vorbis with the Web Media Extensions (installed on most Windows 10/11 desktops).
- **Linux (GStreamer):** with `gstreamer1.0-plugins-base` and `-good`: WebM (VP8/VP9, Vorbis/Opus), Ogg (Theora,
  Vorbis), WAV, FLAC, Matroska, MP4 containers; H.264/H.265/AAC need `gstreamer1.0-libav` (or `-plugins-bad`/`-ugly`).
- **macOS and iOS (AVFoundation):** MP4/M4V/MOV (H.264, HEVC, AAC), MP3, WAV, AIFF, CAF; no WebM.
- **Android:** the device's (MP4/H.264/AAC, WebM/VP8/VP9, MP3, Ogg, WAV everywhere).

Portable choice: MP4 with H.264 and AAC plays everywhere except on Linux systems without `gstreamer1.0-libav`; WebM
plays on Linux, Android and Windows with the Web Media Extensions.

Sources: file paths, absolute `file`, `http` and `https` URIs, and streams (above). Relative paths and URIs are
resolved against the application's directory.

## Verification

| Platform | Status | Evidence |
|---|---|---|
| Headless (every OS) | Verified | `MediaPlayerTests` (lifecycle, events on the UI thread, AutoPlay, frames and their pixels, `DrawFrame`, seek and clamping, throttled `PositionChanged`, speed, end and restart, loop, pause/stop/toggle, close and reopen, the failure kinds, files and relative paths, buffering, script commands, volume/mute/balance, `WINFORMS_NT_MEDIA` selection, dispose, design mode) and `MediaPlayerViewTests` (the four stretch modes with the letterbox in snapshots, poster, transport bar clicks and slider drag, speed menu, keyboard shortcuts, auto-hide with a manual clock, click/double click, touch tap and double tap, full screen in and out, audio layout, failure message, external player, right to left, the accessibility tree and actions, German texts, theme snapshots) in `tests/System.Windows.Forms.Tests/Modern`; W19: `MediaCaptionTests` (WebVTT and SRT parsing with their edge cases, timestamps, encodings, sidecar tracks and their cue timing, files next to the media, the CC toggle and the language kept for the next media, embedded text tracks and the backend's selection, cues without an end, rendering: the box color over the video, the white text, the line height and the scale, placement by the cue settings, above the transport bar, the CC button as a toggle and as a menu, the C key), `MediaStreamTests` (seekable streams read by the backend, the stream's position, the content type, forward-only streams and backends without streams through temporary files, format sniffing), audio and video track selection, `MediaSystemControlsTests` (metadata from the media and set, sessions following the player through the headless recorder, commands and `Handled`, the view's own player), `MediaPictureInPictureTests` (the mini form: enter, placeholder, the way back by its button, Escape, a double click, its close and its owner's, full screen, a drag, audio only, closing the media; the window mode with a fake platform; the framework mode with a fake backend), `MediaFramePathTests` (the pool's reuse rules, bitmaps over pooled frames) |
| Linux, GStreamer | Verified | `MediaBackendTests.GStreamer_*` decode `samples/Media/bars.webm` (VP8 + Vorbis) and `tone.wav` with GStreamer 1.24 (Ubuntu 24.04): metadata, the SMPTE bar colors in the first frame and in the view's window, playback to the end, seeking, audio only, a missing file ([frame](images/media/media-gstreamer-webm-bars.png)); the embedded subtitles of `bars-subtitles.mkv`: two caption tracks with their languages and title, none shown at first, the German cues at their times drawn in the view, `"caption"` script commands, a switch to English while playing ([picture](images/media/media-gstreamer-subtitles.png)); `MediaStreamTests.GStreamer_*`: `bars.webm` from a `FileStream` through appsrc (the bars, playback to the end, a seek back) and from a forward-only stream through a temporary file; `GStreamer_AudioTracks_AreSelected` (the two audio streams of `bars-subtitles.mkv` with their titles and languages, a switch to the second, reported by `current-audio`); `GStreamer_Metadata_FromTheTags` (`tone-tagged.flac`: title, artist, album and the red cover; a movie's stream titles are not its title); `MediaSystemControlsTests.Mpris_OnAPrivateSessionBus` (a `dbus-daemon` of its own: the bus name listed, `PlaybackStatus`, `Metadata` with title, artist, album, length and `mpris:artUrl`, `CanGoNext`, `GetAll` of the root interface through `gdbus call`; `PlayPause`, `Pause`, `SetPosition`, `Seek`, `Next` and `Play` from gdbus driving the player; `busctl introspect` and `busctl tree`; the name released at close). `Gallery --media-features-smoke` under `dbus-run-session` and Xvfb on the X11 and SDL3 backends: the sidecar captions (`bars.vtt`, `bars.de.srt`) with a cue at 0.3 s, the progress of a local file, the balance, the MPRIS session, the picture-in-picture mini form, the clip from a stream (the bars): `MEDIAFEATURES PASSED` on both. The Gallery's media demo (`--media-smoke`) plays it on the X11 backend under Xvfb, read back from the X server ([screenshot](images/media/linux-x11-gallery.png)), and on SDL3; no sound device here, the audio went to the silent sink. The CI workflow (ubuntu-latest) installs GStreamer and runs both (`WINFORMS_NT_REQUIRE_GSTREAMER=1`) |
| Windows, Media Foundation | Verified (CI run 44438638164, windows-latest); W19 compile-checked only | `MediaFoundationTests` (tests/System.Windows.Forms.Win32.Tests) decode `bars.mp4` (H.264 + AAC) and check the bars, play to the end, seek, a missing file; the Gallery media smoke run plays it in a real Win32 window and checks the bars in the screen capture (ci.yml, windows-latest). Compile-checked here; the port is WPF-NT's backend, verified there on windows-latest. W19 (timed text, stream selection, `GetBuffered`, the IStream/IMFByteStream stream source, SystemMediaTransportControls) is compile-checked; the IIDs of the SMTC handlers are checked against windows.media.h's by `WinRTGuids_OfTheSystemMediaTransportControlsHandlers` (the algorithm checked here with Python's hashlib too); ci.yml runs `SystemMediaTransportControls_SessionOfAWindow` and `Gallery --media-features-smoke` on windows-latest (not run yet) |
| macOS, AVFoundation | Verified (mac.yml run 44438642891, macos-latest) | `Gallery --media-smoke` on the AppKit backend opens `bars.mp4` (160x120, 2 s, audio), plays it and finds the white, yellow, green and blue bars in the window's picture. `MediaBackendTests.AVFoundation_Mp4_DecodesTheColorBars` is skipped: AVPlayerItem publishes its status through the main dispatch queue, which only an application's main run loop drains, and the test host has none. W19 (legible output, media selection groups, the resource loader, the audio tap, buffering, Now Playing and the remote commands, AVKit picture in picture) is compile-checked; mac.yml runs `Gallery --media-features-smoke` (not run yet) |
| iOS | Compile error fixed (iOS's `MediaPlayer` namespace hid the type in the shared Gallery page); not run yet; W19 compile-checked against the iOS reference assembly | the Gallery's Media page (bundle clips, AVFoundation); the smoke run logs `MEDIATEST PASSED/FAILED` (not fatal until it has passed once; `WINFORMS_NT_SMOKE_MEDIA_STRICT=1` makes it fatal); the page's self-test now also checks the sidecar captions, the clip from a stream and (logged) picture in picture |
| Android | Verified | API 28 emulator (x86_64, software emulation): `adb shell am start -a android.intent.action.VIEW -d winformsnt://gallery/media-test` opens the Gallery's Media page, which plays `bars.mp4` with `android.media.MediaPlayer` and logs (logcat tag `GalleryMedia`) `opened with Android: 160x120, 2.04 s, audio True`, the decoded bar colors and `MEDIATEST PASSED`; looping playback ran for minutes, the transport bar hid while playing and a tap brought it back for 3 s ([screenshot](images/media/android-gallery.png)). The first run found a crash fixed since: the frames' `Image` must be closed explicitly (disposing the managed peer does not return it to the `ImageReader`). W19, same emulator: the page's self-test (`MEDIATEST PASSED`) also loads the sidecar `bars.vtt` next to the copied clip and shows its cue at 0.3 s ("SMPTE color bars / Top left"), opens the clip from a `FileStream` through `MediaDataSource` (160x120, 2.04 s), and starts picture in picture: `dumpsys activity` shows the activity in the pinned stack and the small window shows only the video with its captions ([picture](images/media/android-pip.png)); `dumpsys media_session` lists the players' sessions ("WinForms-NT media", playing/paused, metadata), the media button session is the video's, and `adb shell media dispatch pause` and `play` pause and resume it; `dumpsys notification` shows the media notification (channel `winformsnt.media`, category transport, public). The first run found two bugs fixed since: the captions after a seek while paused (the position Android reports until the seek completes) and the view docked after the form's other controls in picture in picture |

The clips in `samples/Media` are generated, not third-party content: GStreamer's `videotestsrc pattern=smpte` (160 x 120,
15 fps, 2 s) and `audiotestsrc` (440 Hz sine), made for WPF-NT's media tests:

```sh
gst-launch-1.0 videotestsrc pattern=smpte num-buffers=30 ! video/x-raw,width=160,height=120,framerate=15/1 ! videoconvert \
  ! vp8enc deadline=1 target-bitrate=150000 ! queue ! webmmux name=m ! filesink location=bars.webm \
  audiotestsrc wave=sine freq=440 volume=0.2 num-buffers=44 samplesperbuffer=1000 ! audio/x-raw,rate=22050,channels=1 \
  ! audioconvert ! vorbisenc ! queue ! m.
gst-launch-1.0 videotestsrc pattern=smpte num-buffers=30 ! video/x-raw,width=160,height=120,framerate=15/1 ! videoconvert \
  ! video/x-raw,format=I420 ! x264enc bitrate=150 speed-preset=veryfast key-int-max=15 ! video/x-h264,profile=baseline \
  ! h264parse ! queue ! mp4mux name=m faststart=true ! filesink location=bars.mp4 \
  audiotestsrc wave=sine freq=440 volume=0.2 num-buffers=44 samplesperbuffer=1000 ! audio/x-raw,rate=22050,channels=1 \
  ! audioconvert ! avenc_aac ! aacparse ! queue ! m.
gst-launch-1.0 audiotestsrc wave=sine freq=440 volume=0.2 num-buffers=8 samplesperbuffer=1000 \
  ! audio/x-raw,format=S16LE,rate=8000,channels=1 ! wavenc ! filesink location=tone.wav
```

`tone-tagged.flac` is `tone.wav` as FLAC with Vorbis comments (title "Tone", artist "WinForms-NT", album "Test clips") and a
16 x 16 red cover (`ffmpeg -i tone.wav -i cover.png -map 0:a -map 1:v -c:a flac -c:v png -disposition:v attached_pic
-metadata title=Tone -metadata artist=WinForms-NT -metadata album="Test clips" tone-tagged.flac`, the cover made by
`ffmpeg -f lavfi -i color=c=red:s=16x16:d=1 -frames:v 1 cover.png`), for the metadata test.

`bars.vtt` and `bars.de.srt` are hand-written sidecar captions (loaded with `bars.webm` and `bars.mp4`).
`bars-subtitles.mkv` is `bars.webm` with a second audio stream (an 880 Hz sine from FFmpeg's `lavfi`, French, "Higher
tone") and two SubRip streams (English with a title, German), for the track and embedded caption tests, made with
FFmpeg from two small SRT files (`en.srt`: "First <i>caption</i>" 0.2–0.9 s, "Second caption" 1–1.8 s; `de.srt`:
"Erster Untertitel", "Zweiter Untertitel" at the same times):

```sh
ffmpeg -i bars.webm -f lavfi -i "sine=frequency=880:sample_rate=22050:duration=2" -i en.srt -i de.srt \
  -map 0:v -map 0:a -map 1:a -map 2 -map 3 -c:v copy -c:a:0 copy -c:a:1 libvorbis -ac:a:1 1 -b:a:1 32k -c:s srt \
  -metadata:s:a:0 language=eng -metadata:s:a:0 title=Tone -metadata:s:a:1 language=fre -metadata:s:a:1 title="Higher tone" \
  -metadata:s:s:0 language=eng -metadata:s:s:0 title=English -metadata:s:s:1 language=ger -fflags +bitexact bars-subtitles.mkv
```

`tone-subtitles.mka` is the first audio stream and the subtitles of `bars-subtitles.mkv`, without video, for the caption
test of audio-only media (`ffmpeg -i bars-subtitles.mkv -map 0:a:0 -map 0:s -c copy -fflags +bitexact tone-subtitles.mka`).

Samples: `samples/Gallery` (File > Media player, `--media` opens it, `--media-smoke <png>` and
`--media-features-smoke` are the CI checks; the clip list has `bars-subtitles.mkv`, the log shows the tracks, the
caption script commands, the system's commands and the metadata), `samples/Gallery.Android` and
`samples/Gallery.iOS` (the "Media ›" page, deep link `winformsnt://gallery/media`; `media-test` runs the self-test;
the Android activity declares `SupportsPictureInPicture`, the iOS app the `audio` background mode).

## Not yet

- Script commands from markers of the media itself (Windows Media markers): only the headless player raises them
  (captions raise `"caption"` script commands on every backend). Captions: no `::cue` styles from WebVTT `STYLE`
  blocks, no regions (cues of a region are placed by their own settings), no vertical text, no karaoke timestamps.
- Playlists. Streams of live media (unknown length) are copied to a file to the end before they play.
- Balance on Apple platforms for HTTP Live Streaming (audio taps do not apply to HLS).
- No GPU path: decoded frames are copied once into pooled memory and scaled on the CPU (see [Frames](#frames)).
- No casting. Media Foundation reads no metadata from the media (set `Metadata`). The mini form of picture in
  picture is not resized by its edges (drag only).
- Full screen covers the form's screen through a borderless maximized form; there is no exclusive full-screen mode.
- The SDL3 backend on Windows and macOS uses the system default backend from the Win32 or AppKit assembly, when it is
  deployed with the application (it is with the samples and the NuGet package); it has no system media controls there.
- Not verified on Windows, macOS and iOS yet (compile-checked; their CI checks are written): Media Foundation's timed
  text, stream selection, byte streams and buffered ranges, SystemMediaTransportControls; AVFoundation's legible
  output, media selection, resource loader, audio tap, Now Playing and AVKit picture in picture.
