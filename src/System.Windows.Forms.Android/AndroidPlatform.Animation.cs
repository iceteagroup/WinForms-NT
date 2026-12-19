// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using AChoreographer = Android.Views.Choreographer;
using ASettings = Android.Provider.Settings;

namespace System.Windows.Forms.Platform.Android;

// Animations (docs/ANIMATIONS.md): the frame clock is the Choreographer (vsync on the main thread, frame times on
// System.nanoTime, the clock of Stopwatch), and reduce motion is the animator duration scale of the developer and
// accessibility settings ("Remove animations" sets it to 0).
public sealed partial class AndroidPlatform
{
    private ChoreographerFrameClock? _frameClock;

    /// <summary>The display frames of the Choreographer, for <see cref="Animation.Animation"/>s.</summary>
    public IPlatformFrameClock? FrameClock => _frameClock ??= new ChoreographerFrameClock(this);

    /// <summary>Reduce motion: Settings.Global.ANIMATOR_DURATION_SCALE is 0 ("Remove animations").</summary>
    public bool PrefersReducedMotion
    {
        get
        {
            try
            {
                return IsAnimatorDurationScaleOff(ASettings.Global.GetFloat(Activity.ContentResolver, ASettings.Global.AnimatorDurationScale, 1f));
            }
            catch (Exception)
            {
                return false;
            }
        }
    }

    /// <summary>Whether an animator duration scale turns animations off (pure).</summary>
    internal static bool IsAnimatorDurationScaleOff(float scale) => scale <= 0f;

    /// <summary>One Choreographer frame callback per requested frame; the callbacks run on the main thread and post to the UI thread.</summary>
    private sealed class ChoreographerFrameClock : Java.Lang.Object, AChoreographer.IFrameCallback, IPlatformFrameClock
    {
        private readonly AndroidPlatform _platform;
        private readonly object _lock = new();
        private readonly List<Action<TimeSpan>> _callbacks = [];
        private bool _posted;

        internal ChoreographerFrameClock(AndroidPlatform platform) => _platform = platform;

        public void RequestFrame(Action<TimeSpan> callback)
        {
            lock (_lock)
            {
                _callbacks.Add(callback);
                if (_posted)
                {
                    return;
                }

                _posted = true;
            }

            _platform.RunOnMainThread(() => AChoreographer.Instance!.PostFrameCallback(this));
        }

        public void DoFrame(long frameTimeNanos)
        {
            Action<TimeSpan>[] callbacks;
            lock (_lock)
            {
                callbacks = [.. _callbacks];
                _callbacks.Clear();
                _posted = false;
            }

            TimeSpan time = TimeSpan.FromTicks(frameTimeNanos / 100);
            foreach (Action<TimeSpan> callback in callbacks)
            {
                callback(time);
            }
        }
    }
}
