// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using global::Android.Graphics;
using global::Android.Media;
using global::Android.Media.Session;
using global::Android.OS;
using AContext = Android.Content.Context;
using AMediaMetadata = Android.Media.MediaMetadata;
using AIntent = Android.Content.Intent;
using ANotification = Android.App.Notification;
using ANotificationManager = Android.App.NotificationManager;
using APendingIntent = Android.App.PendingIntent;
using APendingIntentFlags = Android.App.PendingIntentFlags;

namespace System.Windows.Forms.Platform.Android;

/// <summary>
/// The system media controls of Android (docs/MEDIA.md): a <c>MediaSession</c> per player (playback state with its
/// actions, metadata with the cover; the lock screen, Bluetooth and headset buttons, the media controls of the quick
/// settings on Android 11+) and a notification with the <c>MediaStyle</c> (previous, play/pause, next; its buttons go
/// through <see cref="WinFormsMediaButtonReceiver"/>). The notification needs the notification permission on
/// Android 13+ (requested once); without it, the session alone still takes the commands.
/// </summary>
internal sealed class AndroidSystemMediaControls : IPlatformSystemMediaControls
{
    internal const string Channel = "winformsnt.media";
    internal const string ActionPrefix = "org.winformsnt.media.";

    private static readonly List<AndroidMediaSession> s_sessions = new();
    private readonly AndroidPlatform _platform;
    private int _next = 0x5752; // notification ids

    internal AndroidSystemMediaControls(AndroidPlatform platform) => _platform = platform;

    /// <inheritdoc/>
    public IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        AContext context = _platform.Activity;
        if (AndroidDevice.SdkInt >= 33 && _platform.DeviceFeatures.Permissions.Check(Devices.PermissionType.Notifications) != Devices.PermissionStatus.Granted)
        {
            _ = _platform.DeviceFeatures.Permissions.RequestAsync(Devices.PermissionType.Notifications);
        }

        AndroidMediaSession session = new(context, client, _next++);
        lock (s_sessions)
        {
            s_sessions.Add(session);
        }

        return session;
    }

    internal static void Remove(AndroidMediaSession session)
    {
        lock (s_sessions)
        {
            s_sessions.Remove(session);
        }
    }

    /// <summary>A button of a notification (the receiver): to the session of that notification.</summary>
    internal static void Dispatch(string? action, int id)
    {
        AndroidMediaSession? session;
        lock (s_sessions)
        {
            session = s_sessions.Find(s => s.NotificationId == id) ?? (s_sessions.Count > 0 ? s_sessions[^1] : null);
        }

        PlatformMediaCommand? command = action switch
        {
            ActionPrefix + "PLAY" => PlatformMediaCommand.Play,
            ActionPrefix + "PAUSE" => PlatformMediaCommand.Pause,
            ActionPrefix + "NEXT" => PlatformMediaCommand.Next,
            ActionPrefix + "PREVIOUS" => PlatformMediaCommand.Previous,
            ActionPrefix + "STOP" => PlatformMediaCommand.Stop,
            _ => null,
        };
        if (session is not null && command is { } c)
        {
            session.Client.OnCommand(c, TimeSpan.Zero);
        }
    }
}

/// <summary>A player's <c>MediaSession</c> and notification.</summary>
internal sealed class AndroidMediaSession : MediaSession.Callback, IPlatformMediaSession
{
    private readonly AContext _context;
    private readonly MediaSession _session;
    private byte[]? _artworkBytes;
    private Bitmap? _artwork;
    private bool _disposed;

    internal AndroidMediaSession(AContext context, IPlatformMediaSessionClient client, int notificationId)
    {
        _context = context;
        Client = client;
        NotificationId = notificationId;
        _session = new MediaSession(context, "WinForms-NT media " + notificationId);
        _session.SetCallback(this, new Handler(Looper.MainLooper!));
        _session.Active = true;
    }

    internal IPlatformMediaSessionClient Client { get; }

    internal int NotificationId { get; }

    public void Update(PlatformMediaSessionState state)
    {
        if (_disposed)
        {
            return;
        }

        long actions = PlaybackState.ActionPlay | PlaybackState.ActionPlayPause | PlaybackState.ActionStop
            | (state.CanPause ? PlaybackState.ActionPause : 0)
            | (state.CanSeek ? PlaybackState.ActionSeekTo | PlaybackState.ActionFastForward | PlaybackState.ActionRewind : 0)
            | (state.CanGoNext ? PlaybackState.ActionSkipToNext : 0)
            | (state.CanGoPrevious ? PlaybackState.ActionSkipToPrevious : 0);
        PlaybackStateCode code = state.Status switch
        {
            PlatformMediaPlaybackStatus.Playing => PlaybackStateCode.Playing,
            PlatformMediaPlaybackStatus.Paused => PlaybackStateCode.Paused,
            PlatformMediaPlaybackStatus.Stopped => PlaybackStateCode.Stopped,
            _ => PlaybackStateCode.None,
        };
        _session.SetPlaybackState(new PlaybackState.Builder()
            .SetActions(actions)!
            .SetState(code, (long)state.Position.TotalMilliseconds, (float)(state.Rate > 0 ? state.Rate : 1), SystemClock.ElapsedRealtime())!
            .Build());

        if (!ReferenceEquals(state.Artwork, _artworkBytes))
        {
            _artworkBytes = state.Artwork;
            _artwork?.Dispose();
            _artwork = state.Artwork is { Length: > 0 } bytes ? BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length) : null;
        }

        AMediaMetadata.Builder metadata = new();
        metadata.PutString(AMediaMetadata.MetadataKeyTitle, state.Title);
        metadata.PutString(AMediaMetadata.MetadataKeyArtist, state.Artist);
        metadata.PutString(AMediaMetadata.MetadataKeyAlbum, state.Album);
        if (state.Duration is { } duration)
        {
            metadata.PutLong(AMediaMetadata.MetadataKeyDuration, (long)duration.TotalMilliseconds);
        }

        if (_artwork is not null)
        {
            metadata.PutBitmap(AMediaMetadata.MetadataKeyAlbumArt, _artwork);
        }

        _session.SetMetadata(metadata.Build());
        Notify(state);
    }

    /// <summary>The notification with the media style: previous, play/pause, next; compact: play/pause.</summary>
    private void Notify(PlatformMediaSessionState state)
    {
        if (_context.GetSystemService(AContext.NotificationService) is not ANotificationManager manager)
        {
            return;
        }

        if (AndroidDevice.SdkInt >= 26 && manager.GetNotificationChannel(AndroidSystemMediaControls.Channel) is null)
        {
            string name = _context.ApplicationInfo?.LoadLabel(_context.PackageManager!) ?? "Media";
            manager.CreateNotificationChannel(new global::Android.App.NotificationChannel(AndroidSystemMediaControls.Channel, name, global::Android.App.NotificationImportance.Low));
        }

#pragma warning disable CS0618 // Notification.Builder(Context): API < 26.
        ANotification.Builder builder = AndroidDevice.SdkInt >= 26 ? new ANotification.Builder(_context, AndroidSystemMediaControls.Channel) : new ANotification.Builder(_context);
#pragma warning restore CS0618
        int icon = _context.ApplicationInfo?.Icon is int appIcon && appIcon != 0 ? appIcon : global::Android.Resource.Drawable.IcMediaPlay;
        bool playing = state.Status == PlatformMediaPlaybackStatus.Playing;
        List<int> compact = [];
        int index = 0;
        if (state.CanGoPrevious)
        {
            builder.AddAction(Action(global::Android.Resource.Drawable.IcMediaPrevious, "Previous", "PREVIOUS"));
            index++;
        }

        builder.AddAction(playing
            ? Action(global::Android.Resource.Drawable.IcMediaPause, "Pause", "PAUSE")
            : Action(global::Android.Resource.Drawable.IcMediaPlay, "Play", "PLAY"));
        compact.Add(index++);
        if (state.CanGoNext)
        {
            builder.AddAction(Action(global::Android.Resource.Drawable.IcMediaNext, "Next", "NEXT"));
        }

        ANotification.MediaStyle style = new ANotification.MediaStyle().SetMediaSession(_session.SessionToken)!.SetShowActionsInCompactView([.. compact])!;
        AIntent open = _context.PackageManager?.GetLaunchIntentForPackage(_context.PackageName!) ?? new AIntent();
        builder.SetSmallIcon(icon)
            .SetContentTitle(state.Title)!
            .SetContentText(state.Artist)!
            .SetLargeIcon(_artwork)!
            .SetStyle(style)!
            .SetOngoing(playing)!
            .SetShowWhen(false)!
            .SetVisibility(global::Android.App.NotificationVisibility.Public)!
            .SetContentIntent(APendingIntent.GetActivity(_context, NotificationId, open, APendingIntentFlags.UpdateCurrent | APendingIntentFlags.Immutable));
        try
        {
            manager.Notify(NotificationId, builder.Build());
        }
        catch (Java.Lang.SecurityException)
        {
            // No notification permission: the session alone.
        }
    }

    private ANotification.Action Action(int icon, string title, string action)
    {
        AIntent intent = new(_context, typeof(WinFormsMediaButtonReceiver));
        intent.SetAction(AndroidSystemMediaControls.ActionPrefix + action);
        intent.PutExtra("id", NotificationId);
        APendingIntent pending = APendingIntent.GetBroadcast(_context, NotificationId * 8 + action.Length, intent, APendingIntentFlags.UpdateCurrent | APendingIntentFlags.Immutable)!;
#pragma warning disable CS0618 // Notification.Action.Builder(int, ...): Icon overloads need API 23.
        return new ANotification.Action.Builder(icon, title, pending).Build()!;
#pragma warning restore CS0618
    }

    // MediaSession.Callback: the lock screen, Bluetooth, headsets, the quick settings' controls.
    public override void OnPlay() => Client.OnCommand(PlatformMediaCommand.Play, TimeSpan.Zero);

    public override void OnPause() => Client.OnCommand(PlatformMediaCommand.Pause, TimeSpan.Zero);

    public override void OnStop() => Client.OnCommand(PlatformMediaCommand.Stop, TimeSpan.Zero);

    public override void OnSkipToNext() => Client.OnCommand(PlatformMediaCommand.Next, TimeSpan.Zero);

    public override void OnSkipToPrevious() => Client.OnCommand(PlatformMediaCommand.Previous, TimeSpan.Zero);

    public override void OnSeekTo(long pos) => Client.OnCommand(PlatformMediaCommand.SeekTo, TimeSpan.FromMilliseconds(Math.Max(0, pos)));

    public override void OnFastForward() => Client.OnCommand(PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(10));

    public override void OnRewind() => Client.OnCommand(PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(-10));

    void IDisposable.Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        AndroidSystemMediaControls.Remove(this);
        (_context.GetSystemService(AContext.NotificationService) as ANotificationManager)?.Cancel(NotificationId);
        _session.Active = false;
        _session.Release();
        _artwork?.Dispose();
        _artwork = null;
    }
}

/// <summary>The buttons of the media notifications (<see cref="AndroidSystemMediaControls"/>).</summary>
[global::Android.Content.BroadcastReceiver(Name = "org.winformsnt.WinFormsMediaButtonReceiver", Exported = false)]
public sealed class WinFormsMediaButtonReceiver : global::Android.Content.BroadcastReceiver
{
    /// <inheritdoc/>
    public override void OnReceive(AContext? context, AIntent? intent)
        => AndroidSystemMediaControls.Dispatch(intent?.Action, intent?.GetIntExtra("id", 0) ?? 0);
}
