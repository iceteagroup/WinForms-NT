// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Apple;

/// <summary>
/// Picture in picture of the AVFoundation backend (docs/MEDIA.md): AVKit's <c>AVPictureInPictureController</c> over an
/// <c>AVPlayerLayer</c> of the player, added (2 x 2 points) to the layer of the form's view: the system's window shows
/// the video while WinForms-NT's view says it plays there. Started on the main thread (the UI thread on Apple platforms);
/// a start waits until the controller says it is possible (retried for 3 seconds). iOS needs the "audio" background
/// mode in Info.plist (<c>UIBackgroundModes</c>) for picture in picture.
/// </summary>
internal sealed unsafe partial class AVFoundationMediaPlayer
{
    private static readonly ConcurrentDictionary<nint, WeakReference<AVFoundationMediaPlayer>> s_byPipDelegate = new();
    private static nint s_pipDelegateClass;
    private static bool s_avkitLoaded;

    private nint _pipLayer;
    private nint _pipController;
    private nint _pipDelegate;
    private int _pipTries;

    private static bool LoadAVKit()
    {
        if (!s_avkitLoaded)
        {
            s_avkitLoaded = true;
            NativeLibrary.TryLoad("/System/Library/Frameworks/AVKit.framework/AVKit", out _);
        }

        return AVFObjC.Class("AVPictureInPictureController") != 0;
    }

    /// <summary>Gets whether AVKit's picture in picture is available on this device.</summary>
    public bool IsPictureInPictureSupported
        => AVFObjC.EnsureLoaded() is null && LoadAVKit()
            && AVFObjC.MsgSendBoolResult(AVFObjC.Class("AVPictureInPictureController"), AVFObjC.Sel("isPictureInPictureSupported"));

    /// <summary>Starts picture in picture for the video (the main thread).</summary>
    public bool StartPictureInPicture(IPlatformWindow? window)
    {
        nint player = _player;
        if (player == 0 || !IsPictureInPictureSupported)
        {
            return false;
        }

        nint host = HostLayer(window);
        if (host == 0)
        {
            return false;
        }

        StopPictureInPictureNow();
        if (s_pipDelegateClass == 0)
        {
            s_pipDelegateClass = AVFObjC.DefineClass("WFNTPictureInPictureDelegate", "NSObject",
                ("pictureInPictureControllerDidStartPictureInPicture:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnPipStarted, "v@:@"),
                ("pictureInPictureControllerDidStopPictureInPicture:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnPipStopped, "v@:@"),
                ("pictureInPictureController:failedToStartPictureInPictureWithError:", (nint)(delegate* unmanaged<nint, nint, nint, nint, void>)&OnPipFailed, "v@:@@"),
                ("wfntStart:", (nint)(delegate* unmanaged<nint, nint, nint, void>)&OnPipTryStart, "v@:@"));
        }

        _pipLayer = AVFObjC.Retain(AVFObjC.MsgSend(AVFObjC.Class("AVPlayerLayer"), AVFObjC.Sel("playerLayerWithPlayer:"), player));
        AVFObjC.MsgSendRect(_pipLayer, AVFObjC.Sel("setFrame:"), new AVFObjC.CGRect { Width = 2, Height = 2 });
        AVFObjC.MsgSend(host, AVFObjC.Sel("addSublayer:"), _pipLayer);
        _pipController = AVFObjC.MsgSend(AVFObjC.MsgSend(AVFObjC.Class("AVPictureInPictureController"), AVFObjC.Sel("alloc")), AVFObjC.Sel("initWithPlayerLayer:"), _pipLayer);
        if (_pipController == 0)
        {
            StopPictureInPictureNow();
            return false;
        }

        _pipDelegate = AVFObjC.MsgSend(AVFObjC.MsgSend(s_pipDelegateClass, AVFObjC.Sel("alloc")), AVFObjC.Sel("init"));
        s_byPipDelegate[_pipDelegate] = new WeakReference<AVFoundationMediaPlayer>(this);
        AVFObjC.MsgSend(_pipController, AVFObjC.Sel("setDelegate:"), _pipDelegate);
        _pipTries = 0;
        TryStartPictureInPicture();
        return true;
    }

    /// <summary>Starts when the controller is ready (it becomes possible asynchronously), else tries again shortly.</summary>
    private void TryStartPictureInPicture()
    {
        if (_pipController == 0)
        {
            return;
        }

        if (AVFObjC.MsgSendBoolResult(_pipController, AVFObjC.Sel("isPictureInPicturePossible")))
        {
            AVFObjC.MsgSend(_pipController, AVFObjC.Sel("startPictureInPicture"));
        }
        else if (++_pipTries < 30)
        {
            AVFObjC.MsgSendObjectDouble(_pipDelegate, AVFObjC.Sel("performSelector:withObject:afterDelay:"), AVFObjC.Sel("wfntStart:"), 0, 0.1);
        }
        else
        {
            StopPictureInPictureNow();
            _client.OnPictureInPictureChanged(false);
        }
    }

    /// <summary>Stops picture in picture (the main thread).</summary>
    public void StopPictureInPicture()
    {
        if (_pipController != 0 && AVFObjC.MsgSendBoolResult(_pipController, AVFObjC.Sel("isPictureInPictureActive")))
        {
            AVFObjC.MsgSend(_pipController, AVFObjC.Sel("stopPictureInPicture")); // the delegate cleans up
        }
        else
        {
            StopPictureInPictureNow();
        }
    }

    private void StopPictureInPictureNow()
    {
        if (_pipDelegate != 0)
        {
            s_byPipDelegate.TryRemove(_pipDelegate, out _);
            AVFObjC.MsgSend(_pipController, AVFObjC.Sel("setDelegate:"), 0);
            AVFObjC.Release(_pipDelegate);
        }

        AVFObjC.Release(_pipController);
        if (_pipLayer != 0)
        {
            AVFObjC.MsgSend(_pipLayer, AVFObjC.Sel("removeFromSuperlayer"));
            AVFObjC.Release(_pipLayer);
        }

        _pipLayer = _pipController = _pipDelegate = 0;
    }

    /// <summary>The layer to put the player layer in: the content view of the NSWindow (macOS), the key window's root view (iOS).</summary>
    private static nint HostLayer(IPlatformWindow? window)
    {
        nint view;
        if (OperatingSystem.IsMacOS())
        {
            nint nsWindow = window?.NativeHandle ?? 0;
            view = nsWindow == 0 ? 0 : AVFObjC.MsgSend(nsWindow, AVFObjC.Sel("contentView"));
            if (view != 0)
            {
                AVFObjC.MsgSendBool(view, AVFObjC.Sel("setWantsLayer:"), true);
            }
        }
        else
        {
            nint application = AVFObjC.MsgSend(AVFObjC.Class("UIApplication"), AVFObjC.Sel("sharedApplication"));
            nint key = application == 0 ? 0 : AVFObjC.MsgSend(application, AVFObjC.Sel("keyWindow"));
            nint root = key == 0 ? 0 : AVFObjC.MsgSend(key, AVFObjC.Sel("rootViewController"));
            view = root == 0 ? key : AVFObjC.MsgSend(root, AVFObjC.Sel("view"));
        }

        return view == 0 ? 0 : AVFObjC.MsgSend(view, AVFObjC.Sel("layer"));
    }

    private static AVFoundationMediaPlayer? PipPlayer(nint self)
        => s_byPipDelegate.TryGetValue(self, out WeakReference<AVFoundationMediaPlayer>? weak) && weak.TryGetTarget(out AVFoundationMediaPlayer? player) ? player : null;

    [UnmanagedCallersOnly]
    private static void OnPipStarted(nint self, nint cmd, nint controller) => PipPlayer(self)?._client.OnPictureInPictureChanged(true);

    [UnmanagedCallersOnly]
    private static void OnPipStopped(nint self, nint cmd, nint controller)
    {
        if (PipPlayer(self) is { } player)
        {
            player.StopPictureInPictureNow();
            player._client.OnPictureInPictureChanged(false);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnPipFailed(nint self, nint cmd, nint controller, nint error)
    {
        if (PipPlayer(self) is { } player)
        {
            System.Diagnostics.Trace.WriteLine("WinForms-NT AVFoundation: picture in picture failed: "
                + AVFObjC.ToManagedString(AVFObjC.MsgSend(error, AVFObjC.Sel("localizedDescription"))));
            player.StopPictureInPictureNow();
            player._client.OnPictureInPictureChanged(false);
        }
    }

    [UnmanagedCallersOnly]
    private static void OnPipTryStart(nint self, nint cmd, nint argument) => PipPlayer(self)?.TryStartPictureInPicture();
}
