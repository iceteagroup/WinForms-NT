// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Apple;

/// <summary>
/// The system media controls of macOS and iOS (docs/MEDIA.md): <c>MPNowPlayingInfoCenter</c> (title, artist, album,
/// cover, duration, elapsed time, rate; the playback state on macOS) and <c>MPRemoteCommandCenter</c> (play, pause,
/// toggle, stop, next, previous, change position, skip forward and backward: the media keys, the Control Center, the
/// lock screen, AirPods). Both are one per process: the session updated last while playing is the one shown and the
/// one the commands go to. Objective-C runtime calls, as the AVFoundation backend; the artwork's request handler is a
/// global block made by hand.
/// </summary>
internal sealed unsafe class AppleSystemMediaControls : IPlatformSystemMediaControls
{
    private static readonly List<AppleMediaSession> s_sessions = new();
    private static AppleMediaSession? s_current;
    private static bool s_loaded;
    private static string? s_error;
    private static nint s_target;
    private static nint s_artworkBlock;
    private static nint s_artworkImage;

    // MediaPlayer framework constants (NSString keys).
    private static nint s_keyTitle;
    private static nint s_keyArtist;
    private static nint s_keyAlbum;
    private static nint s_keyArtwork;
    private static nint s_keyDuration;
    private static nint s_keyElapsed;
    private static nint s_keyRate;
    private static nint s_keyMediaType;

    /// <inheritdoc/>
    public IPlatformMediaSession CreateSession(IPlatformMediaSessionClient client, IPlatformWindow? window)
    {
        if (Load() is { } error)
        {
            throw new PlatformNotSupportedException(error);
        }

        AppleMediaSession session = new(client);
        lock (s_sessions)
        {
            s_sessions.Add(session);
        }

        return session;
    }

    private static string? Load()
    {
        if (s_loaded)
        {
            return s_error;
        }

        s_loaded = true;
        if (AVFObjC.EnsureLoaded() is { } avf)
        {
            return s_error = avf;
        }

        if (!NativeLibrary.TryLoad("/System/Library/Frameworks/MediaPlayer.framework/MediaPlayer", out nint mediaPlayer)
            || AVFObjC.Class("MPRemoteCommandCenter") == 0)
        {
            return s_error = "WinForms-NT: the MediaPlayer framework (MPRemoteCommandCenter) is not available.";
        }

        nint Key(string name) => NativeLibrary.TryGetExport(mediaPlayer, name, out nint address) ? *(nint*)address : 0;
        s_keyTitle = Key("MPMediaItemPropertyTitle");
        s_keyArtist = Key("MPMediaItemPropertyArtist");
        s_keyAlbum = Key("MPMediaItemPropertyAlbumTitle");
        s_keyArtwork = Key("MPMediaItemPropertyArtwork");
        s_keyDuration = Key("MPMediaItemPropertyPlaybackDuration");
        s_keyElapsed = Key("MPNowPlayingInfoPropertyElapsedPlaybackTime");
        s_keyRate = Key("MPNowPlayingInfoPropertyPlaybackRate");
        s_keyMediaType = Key("MPNowPlayingInfoPropertyMediaType");

        // The target of the remote commands: one method per command, returning MPRemoteCommandHandlerStatus.
        nint cls = AVFObjC.DefineClass("WFNTRemoteCommandTarget", "NSObject",
            ("wfntPlay:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnPlay, "q@:@"),
            ("wfntPause:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnPause, "q@:@"),
            ("wfntToggle:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnToggle, "q@:@"),
            ("wfntStop:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnStop, "q@:@"),
            ("wfntNext:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnNext, "q@:@"),
            ("wfntPrevious:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnPrevious, "q@:@"),
            ("wfntPosition:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnPosition, "q@:@"),
            ("wfntSkipForward:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnSkipForward, "q@:@"),
            ("wfntSkipBackward:", (nint)(delegate* unmanaged<nint, nint, nint, nint>)&OnSkipBackward, "q@:@"));
        s_target = AVFObjC.MsgSend(AVFObjC.MsgSend(cls, AVFObjC.Sel("alloc")), AVFObjC.Sel("init"));
        nint center = CommandCenter();
        void Add(string command, string action) =>
            AVFObjC.MsgSend(AVFObjC.MsgSend(center, AVFObjC.Sel(command)), AVFObjC.Sel("addTarget:action:"), s_target, AVFObjC.Sel(action));
        Add("playCommand", "wfntPlay:");
        Add("pauseCommand", "wfntPause:");
        Add("togglePlayPauseCommand", "wfntToggle:");
        Add("stopCommand", "wfntStop:");
        Add("nextTrackCommand", "wfntNext:");
        Add("previousTrackCommand", "wfntPrevious:");
        Add("changePlaybackPositionCommand", "wfntPosition:");
        Add("skipForwardCommand", "wfntSkipForward:");
        Add("skipBackwardCommand", "wfntSkipBackward:");
        s_artworkBlock = CreateArtworkBlock();
        return null;
    }

    private static nint CommandCenter() => AVFObjC.MsgSend(AVFObjC.Class("MPRemoteCommandCenter"), AVFObjC.Sel("sharedCommandCenter"));

    private static nint InfoCenter() => AVFObjC.MsgSend(AVFObjC.Class("MPNowPlayingInfoCenter"), AVFObjC.Sel("defaultCenter"));

    /// <summary>Shows <paramref name="session"/>'s state (the UI thread).</summary>
    internal static void Show(AppleMediaSession session, PlatformMediaSessionState state)
    {
        lock (s_sessions)
        {
            // The session shown: this one when it plays or nothing else plays.
            if (state.Status != PlatformMediaPlaybackStatus.Playing && s_current is { } current && current != session && current.State?.Status == PlatformMediaPlaybackStatus.Playing)
            {
                return;
            }

            s_current = session;
        }

        nint center = CommandCenter();
        void Enable(string command, bool enabled) => AVFObjC.MsgSendBool(AVFObjC.MsgSend(center, AVFObjC.Sel(command)), AVFObjC.Sel("setEnabled:"), enabled);
        Enable("playCommand", true);
        Enable("pauseCommand", state.CanPause);
        Enable("togglePlayPauseCommand", true);
        Enable("stopCommand", true);
        Enable("nextTrackCommand", state.CanGoNext);
        Enable("previousTrackCommand", state.CanGoPrevious);
        Enable("changePlaybackPositionCommand", state.CanSeek);
        Enable("skipForwardCommand", state.CanSeek);
        Enable("skipBackwardCommand", state.CanSeek);

        nint info = AVFObjC.MsgSend(AVFObjC.Class("NSMutableDictionary"), AVFObjC.Sel("dictionary"));
        void Set(nint key, nint value)
        {
            if (key != 0 && value != 0)
            {
                AVFObjC.MsgSend(info, AVFObjC.Sel("setObject:forKey:"), value, key);
            }
        }

        nint Number(double value) => AVFObjC.MsgSendDouble(AVFObjC.Class("NSNumber"), AVFObjC.Sel("numberWithDouble:"), value);
        Set(s_keyTitle, state.Title is null ? 0 : AVFObjC.String(state.Title));
        Set(s_keyArtist, state.Artist is null ? 0 : AVFObjC.String(state.Artist));
        Set(s_keyAlbum, state.Album is null ? 0 : AVFObjC.String(state.Album));
        if (state.Duration is { } duration)
        {
            Set(s_keyDuration, Number(duration.TotalSeconds));
        }

        Set(s_keyElapsed, Number(state.Position.TotalSeconds));
        Set(s_keyRate, Number(state.Rate));
        Set(s_keyMediaType, AVFObjC.MsgSendInt(AVFObjC.Class("NSNumber"), AVFObjC.Sel("numberWithInt:"), state.IsVideo ? 2 : 1)); // MPNowPlayingInfoMediaType
        Set(s_keyArtwork, Artwork(session, state.Artwork));
        AVFObjC.MsgSend(InfoCenter(), AVFObjC.Sel("setNowPlayingInfo:"), info);
        if (OperatingSystem.IsMacOS())
        {
            // MPNowPlayingPlaybackState: playing 1, paused 2, stopped 3.
            long playback = state.Status switch
            {
                PlatformMediaPlaybackStatus.Playing => 1,
                PlatformMediaPlaybackStatus.Paused => 2,
                _ => 3,
            };
            AVFObjC.MsgSendLong(InfoCenter(), AVFObjC.Sel("setPlaybackState:"), playback);
        }
    }

    /// <summary>An <c>MPMediaItemArtwork</c> for the cover (the image of the session shown), or 0.</summary>
    private static nint Artwork(AppleMediaSession session, byte[]? artwork)
    {
        if (artwork is not { Length: > 0 } || s_artworkBlock == 0)
        {
            return 0;
        }

        if (!ReferenceEquals(session.ArtworkBytes, artwork) || session.ArtworkImage == 0)
        {
            AVFObjC.Release(session.ArtworkImage);
            session.ArtworkImage = 0;
            session.ArtworkBytes = artwork;
            fixed (byte* bytes = artwork)
            {
                nint data = AVFObjC.MsgSend(AVFObjC.Class("NSData"), AVFObjC.Sel("dataWithBytes:length:"), (nint)bytes, artwork.Length);
                session.ArtworkImage = OperatingSystem.IsMacOS()
                    ? AVFObjC.MsgSend(AVFObjC.MsgSend(AVFObjC.Class("NSImage"), AVFObjC.Sel("alloc")), AVFObjC.Sel("initWithData:"), data)
                    : AVFObjC.Retain(AVFObjC.MsgSend(AVFObjC.Class("UIImage"), AVFObjC.Sel("imageWithData:"), data));
            }
        }

        if (session.ArtworkImage == 0)
        {
            return 0;
        }

        s_artworkImage = session.ArtworkImage;
        AVFObjC.CGSize size = AVFObjC.MsgSendSize(session.ArtworkImage, AVFObjC.Sel("size"));
        nint item = AVFObjC.MsgSend(AVFObjC.Class("MPMediaItemArtwork"), AVFObjC.Sel("alloc"));
        item = AVFObjC.MsgSendSizeObject(item, AVFObjC.Sel("initWithBoundsSize:requestHandler:"), size, s_artworkBlock);
        return AVFObjC.MsgSend(item, AVFObjC.Sel("autorelease"));
    }

    internal static void Remove(AppleMediaSession session)
    {
        bool clear;
        lock (s_sessions)
        {
            s_sessions.Remove(session);
            clear = s_current == session;
            if (clear)
            {
                s_current = s_sessions.Count > 0 ? s_sessions[^1] : null;
            }
        }

        if (clear)
        {
            if (s_current?.State is { } state)
            {
                Show(s_current, state);
            }
            else
            {
                AVFObjC.MsgSend(InfoCenter(), AVFObjC.Sel("setNowPlayingInfo:"), 0);
                if (OperatingSystem.IsMacOS())
                {
                    AVFObjC.MsgSendLong(InfoCenter(), AVFObjC.Sel("setPlaybackState:"), 3);
                }
            }
        }

        if (s_artworkImage == session.ArtworkImage)
        {
            s_artworkImage = 0;
        }

        AVFObjC.Release(session.ArtworkImage);
        session.ArtworkImage = 0;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Remote commands (the main thread)
    // -----------------------------------------------------------------------------------------------------------------

    private static nint Send(PlatformMediaCommand command, TimeSpan position = default)
    {
        AppleMediaSession? session;
        lock (s_sessions)
        {
            session = s_current;
        }

        if (session is null)
        {
            return 2; // MPRemoteCommandHandlerStatusNoActionableNowPlayingItem
        }

        session.Client.OnCommand(command, position);
        return 0; // MPRemoteCommandHandlerStatusSuccess
    }

    [UnmanagedCallersOnly]
    private static nint OnPlay(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.Play);

    [UnmanagedCallersOnly]
    private static nint OnPause(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.Pause);

    [UnmanagedCallersOnly]
    private static nint OnToggle(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.TogglePlayPause);

    [UnmanagedCallersOnly]
    private static nint OnStop(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.Stop);

    [UnmanagedCallersOnly]
    private static nint OnNext(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.Next);

    [UnmanagedCallersOnly]
    private static nint OnPrevious(nint self, nint cmd, nint e) => Send(PlatformMediaCommand.Previous);

    [UnmanagedCallersOnly]
    private static nint OnPosition(nint self, nint cmd, nint e)
        => Send(PlatformMediaCommand.SeekTo, TimeSpan.FromSeconds(Math.Max(0, AVFObjC.MsgSendDoubleResult(e, AVFObjC.Sel("positionTime")))));

    [UnmanagedCallersOnly]
    private static nint OnSkipForward(nint self, nint cmd, nint e)
        => Send(PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(Interval(e)));

    [UnmanagedCallersOnly]
    private static nint OnSkipBackward(nint self, nint cmd, nint e)
        => Send(PlatformMediaCommand.SeekBy, TimeSpan.FromSeconds(-Interval(e)));

    private static double Interval(nint e)
    {
        double interval = AVFObjC.MsgSendDoubleResult(e, AVFObjC.Sel("interval"));
        return interval > 0 ? interval : 10;
    }

    // -----------------------------------------------------------------------------------------------------------------
    // The artwork's request handler: a global block (no captures) returning the image of the session shown
    // -----------------------------------------------------------------------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockLiteral
    {
        public nint Isa;
        public int Flags;
        public int Reserved;
        public nint Invoke;
        public nint Descriptor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BlockDescriptor
    {
        public nuint Reserved;
        public nuint Size;
        public nint Signature;
    }

    private static nint CreateArtworkBlock()
    {
        if (!NativeLibrary.TryLoad("/usr/lib/libSystem.B.dylib", out nint system) || !NativeLibrary.TryGetExport(system, "_NSConcreteGlobalBlock", out nint globalBlock))
        {
            return 0;
        }

        var descriptor = (BlockDescriptor*)NativeMemory.AllocZeroed((nuint)sizeof(BlockDescriptor));
        descriptor->Size = (nuint)sizeof(BlockLiteral);
        descriptor->Signature = Marshal.StringToCoTaskMemUTF8("@24@?0{CGSize=dd}8");
        var block = (BlockLiteral*)NativeMemory.AllocZeroed((nuint)sizeof(BlockLiteral));
        block->Isa = globalBlock;
        block->Flags = (1 << 28) | (1 << 30); // BLOCK_IS_GLOBAL | BLOCK_HAS_SIGNATURE
        block->Invoke = (nint)(delegate* unmanaged<nint, AVFObjC.CGSize, nint>)&ArtworkForSize;
        block->Descriptor = (nint)descriptor;
        return (nint)block;
    }

    [UnmanagedCallersOnly]
    private static nint ArtworkForSize(nint block, AVFObjC.CGSize size) => s_artworkImage;
}

/// <summary>A player's entry in Now Playing.</summary>
internal sealed class AppleMediaSession : IPlatformMediaSession
{
    internal AppleMediaSession(IPlatformMediaSessionClient client) => Client = client;

    internal IPlatformMediaSessionClient Client { get; }

    internal PlatformMediaSessionState? State { get; private set; }

    internal byte[]? ArtworkBytes { get; set; }

    internal nint ArtworkImage { get; set; }

    public void Update(PlatformMediaSessionState state)
    {
        State = state;
        AppleSystemMediaControls.Show(this, state);
    }

    public void Dispose() => AppleSystemMediaControls.Remove(this);
}
