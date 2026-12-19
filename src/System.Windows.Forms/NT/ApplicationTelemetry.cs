// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace System.Windows.Forms;

/// <summary>
///  WinForms NT's telemetry for OpenTelemetry and <c>dotnet-counters</c>: a <see cref="Meter"/> and an
///  <see cref="ActivitySource"/> named <c>WinFormsNT</c> (docs/TELEMETRY.md). The meter has a histogram of the time to
///  paint and present a window frame, the frames and pixels painted and the startup time; the activity source has the
///  application's startup, from the process start to the first frame on the screen. Nothing is measured until a
///  listener subscribes.
/// </summary>
public static class ApplicationTelemetry
{
    /// <summary>The name of the meter and the activity source: <c>WinFormsNT</c>.</summary>
    public const string Name = "WinFormsNT";

    private static readonly string s_version = typeof(ApplicationTelemetry).Assembly.GetName().Version?.ToString() ?? "1.0.0";
    private static long s_frames;
    private static long s_pixels;
    private static int s_started;

    /// <summary>The activity source: <c>startup</c> (process start to first frame).</summary>
    public static ActivitySource ActivitySource { get; } = new(Name, s_version);

    /// <summary>The meter: <c>ui.frame.duration</c>, <c>ui.frames</c>, <c>ui.pixels.painted</c>, <c>ui.startup.duration</c>.</summary>
    public static Meter Meter { get; } = new(Name, s_version);

    private static readonly Histogram<double> s_frameDuration = Meter.CreateHistogram<double>(
        "ui.frame.duration", "ms", "The time to paint and present a window frame.");

    private static readonly Histogram<double> s_startupDuration = Meter.CreateHistogram<double>(
        "ui.startup.duration", "ms", "The time from the process start to the first frame presented.");

    static ApplicationTelemetry()
    {
        Meter.CreateObservableCounter("ui.frames", () => Interlocked.Read(ref s_frames), "{frame}", "Window frames presented.");
        Meter.CreateObservableCounter("ui.pixels.painted", () => Interlocked.Read(ref s_pixels), "{pixel}", "Pixels painted (the invalid areas).");
    }

    /// <summary>A frame painted and presented: <paramref name="startTimestamp"/> is when its painting began.</summary>
    internal static void OnFrame(long startTimestamp, Rectangle deviceDirty)
    {
        Interlocked.Increment(ref s_frames);
        Interlocked.Add(ref s_pixels, (long)deviceDirty.Width * deviceDirty.Height);
        if (s_frameDuration.Enabled)
        {
            s_frameDuration.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
        }

        if (s_started == 0 && Interlocked.Exchange(ref s_started, 1) == 0)
        {
            OnStartupComplete();
        }
    }

    private static void OnStartupComplete()
    {
        DateTime end = DateTime.UtcNow;
        DateTime start;
        try
        {
            using Process process = Process.GetCurrentProcess();
            start = process.StartTime.ToUniversalTime();
        }
        catch (Exception e) when (e is InvalidOperationException or NotSupportedException or PlatformNotSupportedException)
        {
            return;
        }

        if (s_startupDuration.Enabled)
        {
            s_startupDuration.Record((end - start).TotalMilliseconds);
        }

        using Activity? activity = ActivitySource.HasListeners()
            ? ActivitySource.StartActivity("startup", ActivityKind.Internal, parentContext: default, startTime: start)
            : null;
        activity?.SetEndTime(end);
    }
}
