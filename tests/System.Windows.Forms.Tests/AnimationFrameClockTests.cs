// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Linux;
using System.Windows.Forms.Platform.Linux.DBus;
using System.Windows.Forms.Platform.Sdl;
using Mac = System.Windows.Forms.Platform.Mac;

namespace System.Windows.Forms.Tests;

/// <summary>The frame clocks of the platforms (paced by the refresh rate, display links with their fallback) and the reduce motion helpers.</summary>
public class AnimationFrameClockTests
{
    private static TimeSpan Ms(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    [Theory]
    [InlineData(0, 0, 10, 10)]
    [InlineData(5, 0, 10, 10)]
    [InlineData(10, 0, 10, 20)]       // strictly after: the frame at 10 is over
    [InlineData(12, 3, 10, 13)]
    [InlineData(1, 3, 10, 3)]         // before the phase
    [InlineData(-25, 3, 10, -17)]
    public void NextFrameTime_IsTheNextGridPoint(double now, double phase, double interval, double expected)
        => Assert.Equal(Ms(expected), PacedFrameClock.NextFrameTime(Ms(now), Ms(phase), Ms(interval)));

    [Theory]
    [InlineData(60, 60)]
    [InlineData(144, 144)]
    [InlineData(59.94, 59.94)]
    [InlineData(0, 60)]
    [InlineData(double.NaN, 60)]
    [InlineData(5000, 60)]
    public void RefreshRate_IsSanitized(double rate, double expected)
        => Assert.Equal(expected, new PacedFrameClock(rate).RefreshRate);

    [Fact]
    public void PacedClock_DeliversFramesOnTheGrid()
    {
        using PacedFrameClock clock = new(100);
        TimeSpan phase = Stopwatch.GetElapsedTime(0);
        clock.SetVerticalBlank(phase);
        List<TimeSpan> frames = [];
        using SemaphoreSlim done = new(0);
        void Request() => clock.RequestFrame(time =>
        {
            lock (frames)
            {
                frames.Add(time);
            }

            if (frames.Count < 5)
            {
                Request();
            }
            else
            {
                done.Release();
            }
        });

        Request();
        Assert.True(done.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(5, frames.Count);
        for (int i = 0; i < frames.Count; i++)
        {
            // On the 10 ms grid of the vertical blank, one frame per refresh at most.
            double offset = (frames[i] - phase).TotalMilliseconds;
            Assert.Equal(0, offset % 10, 3);
            if (i > 0)
            {
                Assert.True(frames[i] > frames[i - 1]);
            }
        }
    }

    private sealed class FakeSource
    {
        public int Starts;
        public int Stops;
        public bool CanStart = true;

        public bool Start()
        {
            Starts++;
            return CanStart;
        }

        public void Stop() => Stops++;
    }

    [Fact]
    public void DisplayLink_DeliversAtTheVerticalBlankAndStopsWhenIdle()
    {
        FakeSource source = new();
        using DisplayLinkFrameClock clock = new(source.Start, source.Stop, new PacedFrameClock(60));
        TimeSpan? delivered = null;
        clock.RequestFrame(t => delivered = t);
        Assert.True(clock.IsRunning);
        Assert.Equal(1, source.Starts);

        TimeSpan vblank = Stopwatch.GetElapsedTime(0);
        clock.OnVerticalBlank(vblank);
        Assert.Equal(vblank, delivered);

        // Requests while it runs do not start it again.
        clock.RequestFrame(_ => { });
        clock.OnVerticalBlank(vblank + Ms(16));
        Assert.Equal(1, source.Starts);

        for (int i = 0; i < DisplayLinkFrameClock.IdleFrames; i++)
        {
            clock.OnVerticalBlank(vblank + Ms(32 + (16 * i)));
        }

        Assert.False(clock.IsRunning);
        Assert.Equal(1, source.Stops);
    }

    [Fact]
    public void DisplayLink_WithoutASource_UsesTheFallback()
    {
        FakeSource source = new() { CanStart = false };
        using DisplayLinkFrameClock clock = new(source.Start, source.Stop, new PacedFrameClock(120));
        using SemaphoreSlim done = new(0);
        clock.RequestFrame(_ => done.Release());
        Assert.False(clock.IsRunning);
        Assert.True(done.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, clock.Fallback.FrameCount);
    }

    [Fact]
    public void DisplayLink_ThatStopsAnswering_IsGivenUp()
    {
        FakeSource source = new();
        using DisplayLinkFrameClock clock = new(source.Start, source.Stop, new PacedFrameClock(60));
        for (int i = 0; i < DisplayLinkFrameClock.MaxMissed; i++)
        {
            using SemaphoreSlim done = new(0);
            clock.RequestFrame(_ => done.Release());
            Assert.True(done.Wait(TimeSpan.FromSeconds(5)), $"frame {i}");
        }

        // Each miss stopped the source, the next request started it again; the third miss gave it up.
        Assert.True(clock.IsDisabled);
        Assert.False(clock.IsRunning);
        Assert.Equal(DisplayLinkFrameClock.MaxMissed, source.Starts);
        Assert.Equal(DisplayLinkFrameClock.MaxMissed, source.Stops);

        // From then on, the fallback paces the frames.
        using SemaphoreSlim next = new(0);
        clock.RequestFrame(_ => next.Release());
        Assert.True(next.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(DisplayLinkFrameClock.MaxMissed, source.Starts);
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(true, null, false)]
    [InlineData(false, null, true)]
    [InlineData(null, 1.0, false)]
    [InlineData(null, 0.0, true)]
    [InlineData(true, 0.0, true)]
    public void LinuxMotion_GnomeAndKdeSettings(bool? gnome, double? kde, bool reduced)
        => Assert.Equal(reduced, LinuxMotionSettings.IsReduced(gnome, kde));

    [Fact]
    public void LinuxMotion_ReadsThePortalSignal()
    {
        LinuxMotionSettings settings = new();
        DBusWriter body = new();
        body.WriteString(LinuxMotionSettings.GnomeNamespace);
        body.WriteString(LinuxMotionSettings.GnomeKey);
        body.WriteVariantBoolean(false);
        DBusMessage signal = DBusMessage.Parse(DBusMessage.Signal(LinuxMotionSettings.PortalPath, LinuxMotionSettings.SettingsInterface, "SettingChanged", "ssv", body).Serialize(7));

        (string? ns, string? key, object? value) = LinuxMotionSettings.ParseSettingChanged(signal);
        Assert.True(settings.Apply(ns, key, value));
        Assert.True(settings.PrefersReducedMotion);

        Assert.True(settings.Apply(LinuxMotionSettings.GnomeNamespace, LinuxMotionSettings.GnomeKey, true));
        Assert.False(settings.PrefersReducedMotion);
        Assert.True(settings.Apply(LinuxMotionSettings.KdeNamespace, LinuxMotionSettings.KdeKey, 0.0));
        Assert.True(settings.PrefersReducedMotion);
        Assert.False(settings.Apply("org.freedesktop.appearance", "color-scheme", 1u));
        Assert.Equal(0.5, LinuxMotionSettings.AsNumber("0.5"));
        Assert.Null(LinuxMotionSettings.AsBoolean(3));
    }

    [Theory]
    [InlineData(60f, 0, 0, 60)]
    [InlineData(59.94f, 60000, 1001, 60000.0 / 1001)]
    [InlineData(0f, 0, 0, 0)]
    public void Sdl_RefreshRateOfAMode(float rate, int numerator, int denominator, double expected)
        => Assert.Equal(expected, SdlMotion.RefreshRateOf(rate, numerator, denominator), 6);

    [Theory]
    [InlineData(1_000_000UL, 1.0, 1)]                 // Intel: host time in nanoseconds
    [InlineData(24_000_000UL, 125.0 / 3, 1000)]       // Apple silicon: 24 MHz ticks, 125/3 ns each
    public void Mac_HostTimeToStopwatchTime(ulong hostTime, double scale, double expectedMilliseconds)
        => Assert.Equal(expectedMilliseconds, Mac.MacFrameClock.HostTimeToTime(hostTime, scale).TotalMilliseconds, 6);

    [Theory]
    [InlineData(1001L, 60000, 59.94)]
    [InlineData(1L, 120, 120)]
    [InlineData(0L, 0, 0)]
    public void Mac_RefreshRateOfThePeriod(long value, int scale, double expected)
        => Assert.Equal(expected, Mac.MacFrameClock.RefreshRateOf(value, scale), 2);

    [Fact]
    public void Sdl_ClientAreaAnimation()
    {
        Assert.True(SdlMotion.IsReducedClientAreaAnimation(0));
        Assert.False(SdlMotion.IsReducedClientAreaAnimation(1));
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            Assert.False(SdlMotion.WindowsReducedMotion());
            Assert.False(SdlMotion.MacReducedMotion());
        }
    }
}
