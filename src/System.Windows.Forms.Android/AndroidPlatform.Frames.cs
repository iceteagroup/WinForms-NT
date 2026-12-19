// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections.Generic;
using JavaSystem = Java.Lang.JavaSystem;

namespace System.Windows.Forms.Platform.Android;

// Frame statistics of touch scrolling: while a finger pans or a fling runs (AndroidPlatform.Touch.cs), the frames drawn by
// the view are recorded and summarized in the log when the scroll ends (adb logcat -s WinFormsNT.Frames): frames per
// second against the refresh rate, frame intervals, frames that missed the display's refresh, and the time spent in
// each stage (scroll steps, strip paints and pixel moves inside them, the conversion and copy of presented pixels).
public sealed partial class AndroidPlatform
{
    // ---------------------------------------------------------------------------------------------------------
    // Scroll frame statistics
    // ---------------------------------------------------------------------------------------------------------

    private const string FramesTag = "WinFormsNT.Frames";

    private bool _scrollStats;                  // UI thread: a pan or fling is being measured
    private int _panSteps;                      // UI thread
    private double _panWorkTotal, _panWorkMax;  // UI thread, ms
    private volatile bool _recordFrames;        // main thread records the frames it draws while true
    private int _presents;                      // UI thread
    private double _presentTotal, _presentMax;  // UI thread, ms converting the dirty pixels
    private long _presentPixels;                // UI thread
    private int _uploads;                       // main thread
    private double _uploadTotal, _uploadMax;    // main thread, ms copying into the Android bitmap
    private double _drawTotal, _drawMax;        // main thread, ms in the view's onDraw
    private readonly List<long> _frameTimes = []; // main thread
    private long _statsStart;                   // main thread

    /// <summary>A finger started panning: measures the frames until the pan (and its fling) ends (UI thread).</summary>
    private void BeginScrollStats()
    {
        if (_scrollStats)
        {
            return;
        }

        _scrollStats = true;
        _panSteps = 0;
        _panWorkTotal = _panWorkMax = 0;
        _presents = 0;
        _presentTotal = _presentMax = 0;
        _presentPixels = 0;
        RunOnMainThread(() =>
        {
            _uploads = 0;
            _uploadTotal = _uploadMax = _drawTotal = _drawMax = 0;
            _frameTimes.Clear();
            _statsStart = JavaSystem.NanoTime();
            _recordFrames = true;
        });
    }

    /// <summary>The time the UI thread spent in one scroll step (moving pixels, invalidating).</summary>
    private void RecordPanWork(double ms)
    {
        if (_scrollStats)
        {
            _panSteps++;
            _panWorkTotal += ms;
            _panWorkMax = Math.Max(_panWorkMax, ms);
        }
    }

    /// <summary>The pan and its fling ended: logs the frames drawn meanwhile (UI thread).</summary>
    private void EndScrollStats()
    {
        if (!_scrollStats)
        {
            return;
        }

        _scrollStats = false;
        int steps = _panSteps;
        double workAvg = steps == 0 ? 0 : _panWorkTotal / steps;
        double workMax = _panWorkMax;
        string parts = $"all scroll steps total {_panWorkTotal:0} ms; layer bands {NTScrollLayer.BandCount}, longest {NTScrollLayer.BandMaxMilliseconds:0.0} ms, absorbed {NTScrollLayer.AbsorbedCount}";
        NTScrollLayer.BandCount = 0;
        NTScrollLayer.AbsorbedCount = 0;
        NTScrollLayer.BandMaxMilliseconds = 0;
        string present = _presents == 0 ? "no presents"
            : $"present (UI thread, convert) {_presents}x avg {_presentTotal / _presents:0.00} max {_presentMax:0.00} ms, {_presentPixels / _presents / 1000}k px avg";
        RunOnMainThread(() =>
        {
            _recordFrames = false;
            LogScrollStats(steps, workAvg, workMax);
            int frames = Math.Max(1, _frameTimes.Count);
            global::Android.Util.Log.Info(
                FramesTag,
                $"  {present}; upload (main, copy) {_uploads}x avg {(_uploads == 0 ? 0 : _uploadTotal / _uploads):0.00} max {_uploadMax:0.00} ms; "
                + $"onDraw (main) avg {_drawTotal / frames:0.00} max {_drawMax:0.00} ms; {parts}");
        });
    }

    /// <summary>The view drew a frame (main thread).</summary>
    private void RecordFrame()
    {
        if (_recordFrames)
        {
            _frameTimes.Add(JavaSystem.NanoTime());
        }
    }

    /// <summary>The view's onDraw took <paramref name="ms"/> (main thread).</summary>
    internal void RecordDraw(double ms)
    {
        if (_recordFrames)
        {
            _drawTotal += ms;
            _drawMax = Math.Max(_drawMax, ms);
        }
    }

    /// <summary>A window converted <paramref name="pixels"/> dirty pixels for the main thread in <paramref name="ms"/> (UI thread).</summary>
    internal void RecordPresent(double ms, int pixels)
    {
        if (_scrollStats)
        {
            _presents++;
            _presentTotal += ms;
            _presentMax = Math.Max(_presentMax, ms);
            _presentPixels += pixels;
        }
    }

    /// <summary>A window copied its pending pixels into the Android bitmap in <paramref name="ms"/> (main thread).</summary>
    internal void RecordUpload(double ms)
    {
        if (_recordFrames)
        {
            _uploads++;
            _uploadTotal += ms;
            _uploadMax = Math.Max(_uploadMax, ms);
        }
    }

    private void LogScrollStats(int steps, double workAvg, double workMax)
    {
        float refresh = 60;
        try
        {
#pragma warning disable CA1422 // DefaultDisplay: obsolete on API 30+, where Activity.Display is used
            refresh = (OperatingSystem.IsAndroidVersionAtLeast(30) ? Activity.Display : Activity.WindowManager?.DefaultDisplay)?.RefreshRate ?? 60;
#pragma warning restore CA1422
        }
        catch (Java.Lang.Exception)
        {
        }

        double vsync = 1000.0 / refresh;
        double seconds = (JavaSystem.NanoTime() - _statsStart) / 1e9;
        List<double> intervals = [];
        int pauses = 0;
        for (int i = 1; i < _frameTimes.Count; i++)
        {
            // Over 100 ms without a frame: the finger stopped moving (nothing to draw), not a slow frame.
            double interval = (_frameTimes[i] - _frameTimes[i - 1]) / 1e6;
            if (interval > 100)
            {
                pauses++;
            }
            else
            {
                intervals.Add(interval);
            }
        }

        if (intervals.Count == 0)
        {
            global::Android.Util.Log.Info(FramesTag, $"scroll {seconds:0.00} s: {_frameTimes.Count} frames drawn (display {refresh:0} Hz), {steps} scroll steps");
            return;
        }

        int dropped = 0;
        double sum = 0;
        foreach (double interval in intervals)
        {
            sum += interval;
            if (interval > vsync * 1.5)
            {
                // Each whole refresh period beyond the first is a frame the display showed twice.
                dropped += (int)Math.Round(interval / vsync) - 1;
            }
        }

        intervals.Sort();
        double P(double q) => intervals[Math.Min(intervals.Count - 1, (int)(q * intervals.Count))];
        double fps = intervals.Count / (sum / 1000);
        global::Android.Util.Log.Info(
            FramesTag,
            $"scroll {seconds:0.00} s: {_frameTimes.Count} frames, {fps:0} fps while drawing (display {refresh:0} Hz, {vsync:0.0} ms); "
            + $"interval p50 {P(0.5):0.0} p90 {P(0.9):0.0} p99 {P(0.99):0.0} max {intervals[^1]:0.0} ms; "
            + $"missed refreshes {dropped}, pauses {pauses}; scroll steps {steps}, UI thread per step avg {workAvg:0.00} max {workMax:0.00} ms");
    }
}
