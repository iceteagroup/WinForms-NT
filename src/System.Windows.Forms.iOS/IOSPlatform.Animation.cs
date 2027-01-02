// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using CoreAnimation;
using Foundation;
using UIKit;

namespace System.Windows.Forms.Platform.iOS;

// Animations (docs/ANIMATIONS.md): the frame clock is a CADisplayLink (ProMotion rates included), run only while frames
// are requested; its target timestamps are seconds of mach absolute time, the clock of Stopwatch. Reduce motion is
// UIAccessibility.IsReduceMotionEnabled.
public sealed partial class IOSPlatform
{
    private DisplayLinkFrameClock? _frameClock;

    /// <summary>The display frames of a CADisplayLink, for <see cref="Animation.Animation"/>s.</summary>
    public IPlatformFrameClock? FrameClock => _frameClock ??= new DisplayLinkFrameClock();

    /// <summary>Reduce motion (Settings, Accessibility, Motion).</summary>
    public bool PrefersReducedMotion => UIAccessibility.IsReduceMotionEnabled;

    /// <summary>Reduce transparency (Settings, Accessibility, Display and text size).</summary>
    public bool PrefersReducedTransparency => UIAccessibility.IsReduceTransparencyEnabled;

    /// <summary>A CADisplayLink added to the main run loop when a frame is requested and invalidated when none is.</summary>
    private sealed class DisplayLinkFrameClock : IPlatformFrameClock
    {
        private readonly object _lock = new();
        private readonly List<Action<TimeSpan>> _callbacks = [];
        private CADisplayLink? _link;   // main thread

        public void RequestFrame(Action<TimeSpan> callback)
        {
            lock (_lock)
            {
                _callbacks.Add(callback);
            }

            RunOnMainThread(() =>
            {
                if (_link is null)
                {
                    _link = CADisplayLink.Create(OnFrame);
                    _link.AddToRunLoop(NSRunLoop.Main, NSRunLoopMode.Common);
                }

                _link.Paused = false;
            });
        }

        private void OnFrame()
        {
            Action<TimeSpan>[] callbacks;
            lock (_lock)
            {
                callbacks = [.. _callbacks];
                _callbacks.Clear();
            }

            if (callbacks.Length == 0)
            {
                // Nothing animates: the link stops until the next request.
                _link!.Paused = true;
                return;
            }

            TimeSpan time = TimeSpan.FromSeconds(_link!.TargetTimestamp);
            foreach (Action<TimeSpan> callback in callbacks)
            {
                callback(time);
            }
        }
    }
}
