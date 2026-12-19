// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>
///  The frame clock of animations on macOS: a CVDisplayLink of the active displays, whose output callback (on a thread
///  of CoreVideo) delivers each refresh with the host time the frame will be shown (<see cref="DisplayLinkFrameClock"/>:
///  started while frames are requested, stopped when idle). When the link cannot be created (no display) or does not
///  call back, a <see cref="PacedFrameClock"/> at the main screen's maximumFramesPerSecond paces the frames.
/// </summary>
/// <remarks>
///  CVDisplayLink is deprecated since macOS 15 in favor of <c>NSView.displayLink</c> (macOS 14), which calls back on the
///  main run loop of a view; the CoreVideo link keeps working, needs no view, and its callback thread is what the frame
///  clock contract asks for (WinForms-NT posts the tick to the UI thread).
/// </remarks>
internal sealed unsafe class MacFrameClock : IDisposable
{
    private const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";

    private static readonly double s_hostTicksPerTimeSpanTick = HostTimeScale();

    private nint _link;
    private GCHandle _self;
    private int _generation;

    private MacFrameClock(double refreshRate)
    {
        Clock = new DisplayLinkFrameClock(Start, Stop, new PacedFrameClock(refreshRate));
    }

    /// <summary>The clock given to the animations.</summary>
    internal DisplayLinkFrameClock Clock { get; }

    /// <summary>Creates the clock; the refresh rate of the fallback comes from the main screen.</summary>
    internal static MacFrameClock Create(double mainScreenRefreshRate) => new(mainScreenRefreshRate);

    /// <summary>
    ///  The ratio of mach absolute time (CVTimeStamp.hostTime) to nanoseconds, from mach_timebase_info (1 on Intel,
    ///  125/3 on Apple silicon).
    /// </summary>
    private static double HostTimeScale()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return 1;
        }

        try
        {
            MachTimebaseInfo info;
            return mach_timebase_info(&info) == 0 && info.Denom != 0 ? (double)info.Numer / info.Denom : 1;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return 1;
        }
    }

    /// <summary>A host time (mach absolute time units) as a time of the <see cref="Stopwatch"/> clock (CLOCK_UPTIME_RAW in nanoseconds on macOS).</summary>
    internal static TimeSpan HostTimeToTime(ulong hostTime, double numerOverDenom)
        => TimeSpan.FromTicks((long)(hostTime * numerOverDenom / 100));

    /// <summary>The refresh rate of a nominal refresh period (CVTime: value / scale seconds), 0 when it is indefinite.</summary>
    internal static double RefreshRateOf(long timeValue, int timeScale)
        => timeValue > 0 && timeScale > 0 ? (double)timeScale / timeValue : 0;

    private bool Start()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return false;
        }

        if (_link == 0)
        {
            nint link;
            if (CVDisplayLinkCreateWithActiveCGDisplays(&link) != 0 || link == 0)
            {
                return false;
            }

            _self = GCHandle.Alloc(this);
            CVDisplayLinkSetOutputCallback(link, &OnOutput, GCHandle.ToIntPtr(_self));
            CVTime period = CVDisplayLinkGetNominalOutputVideoRefreshPeriod(link);
            double rate = RefreshRateOf(period.TimeValue, period.TimeScale);
            if (rate > 0)
            {
                Clock.Fallback.RefreshRate = rate;
            }

            _link = link;
        }

        Interlocked.Increment(ref _generation);
        return CVDisplayLinkStart(_link) == 0;
    }

    private void Stop()
    {
        nint link = _link;
        if (link == 0)
        {
            return;
        }

        // CVDisplayLinkStop waits for the output callback, and the clock stops the link from that callback when idle:
        // it is stopped from a pool thread, unless the link was started again meanwhile.
        int generation = Interlocked.Increment(ref _generation);
        ThreadPool.QueueUserWorkItem(_ =>
        {
            if (Volatile.Read(ref _generation) == generation && _link == link)
            {
                CVDisplayLinkStop(link);
            }
        });
    }

    [UnmanagedCallersOnly]
    private static int OnOutput(nint link, CVTimeStamp* now, CVTimeStamp* outputTime, ulong flagsIn, ulong* flagsOut, nint context)
    {
        try
        {
            if (GCHandle.FromIntPtr(context).Target is MacFrameClock clock)
            {
                // The time the frame being prepared will be shown (as CADisplayLink's targetTimestamp).
                clock.Clock.OnVerticalBlank(HostTimeToTime(outputTime->HostTime, s_hostTicksPerTimeSpanTick));
            }
        }
        catch (Exception)
        {
            // Nothing may escape to CoreVideo's thread.
        }

        return 0;
    }

    public void Dispose()
    {
        Clock.Dispose();
        if (_link != 0)
        {
            CVDisplayLinkStop(_link);
            CVDisplayLinkRelease(_link);
            _link = 0;
        }

        if (_self.IsAllocated)
        {
            _self.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MachTimebaseInfo
    {
        public uint Numer;
        public uint Denom;
    }

    /// <summary>CVTimeStamp (CVBase.h).</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct CVTimeStamp
    {
        public uint Version;
        public int VideoTimeScale;
        public long VideoTime;
        public ulong HostTime;
        public double RateScalar;
        public long VideoRefreshPeriod;
        public CVSMPTETime SmpteTime;
        public ulong Flags;
        public ulong Reserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CVSMPTETime
    {
        public short Subframes;
        public short SubframeDivisor;
        public uint Counter;
        public uint Type;
        public uint Flags;
        public short Hours;
        public short Minutes;
        public short Seconds;
        public short Frames;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CVTime
    {
        public long TimeValue;
        public int TimeScale;
        public int Flags;
    }

    [DllImport("/usr/lib/libSystem.dylib")]
    private static extern int mach_timebase_info(MachTimebaseInfo* info);

    [DllImport(CoreVideo)]
    private static extern int CVDisplayLinkCreateWithActiveCGDisplays(nint* link);

    [DllImport(CoreVideo)]
    private static extern int CVDisplayLinkSetOutputCallback(nint link, delegate* unmanaged<nint, CVTimeStamp*, CVTimeStamp*, ulong, ulong*, nint, int> callback, nint context);

    [DllImport(CoreVideo)]
    private static extern int CVDisplayLinkStart(nint link);

    [DllImport(CoreVideo)]
    private static extern int CVDisplayLinkStop(nint link);

    [DllImport(CoreVideo)]
    private static extern void CVDisplayLinkRelease(nint link);

    [DllImport(CoreVideo)]
    private static extern CVTime CVDisplayLinkGetNominalOutputVideoRefreshPeriod(nint link);
}
