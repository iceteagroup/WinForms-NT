// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>The animation support of the Win32 backend: reduce motion and the DwmFlush frame clock.</summary>
public class AnimationTimingTests
{
    [Fact]
    public void ClientAreaAnimationOff_IsReducedMotion()
    {
        Assert.True(Win32FrameTiming.IsReduced(0));
        Assert.False(Win32FrameTiming.IsReduced(1));
        Assert.Equal(0x1042u, Win32FrameTiming.SPI_GETCLIENTAREAANIMATION);
        if (!OperatingSystem.IsWindows())
        {
            Assert.False(Win32FrameTiming.ReducedMotion());
            Assert.False(Win32FrameTiming.WaitForVerticalBlank());
        }
    }

    [Fact]
    public void FrameClock_DeliversFrames()
    {
        using ThreadFrameClock clock = new(Win32FrameTiming.WaitForVerticalBlank);
        using ManualResetEventSlim delivered = new();
        TimeSpan frame = TimeSpan.Zero;
        TimeSpan before = ((IPlatformFrameClock)clock).Now;
        clock.RequestFrame(time =>
        {
            frame = time;
            delivered.Set();
        });
        Assert.True(delivered.Wait(TimeSpan.FromSeconds(5)));
        Assert.True(frame >= before);
    }
}
