// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using Xunit.Abstractions;

namespace System.Windows.Forms.Tests;

/// <summary>
///  The fling of the touch backends (<see cref="NTFling"/>, <see cref="NTVelocityTracker"/>): the velocity of the lifted
///  finger, the deceleration curve, and how evenly the whole-pixel steps of a fling are spread over display frames.
/// </summary>
public class FlingTests
{
    private readonly ITestOutputHelper _output;

    public FlingTests(ITestOutputHelper output) => _output = output;

    // -----------------------------------------------------------------------------------------------------------------
    // Velocity of the finger
    // -----------------------------------------------------------------------------------------------------------------

    private static NTVelocityTracker Track(IEnumerable<(long Time, float Y)> samples)
    {
        NTVelocityTracker tracker = new();
        foreach ((long time, float y) in samples)
        {
            tracker.Add(time, 100, y);
        }

        return tracker;
    }

    [Theory]
    [InlineData(0.15f)]
    [InlineData(1f)]
    [InlineData(-3.5f)]
    public void Velocity_OfASteadyDrag_IsItsSpeed(float speed)
    {
        // A move event every 8 ms (a 120 Hz touch screen), positions in whole logical units as some devices report them.
        NTVelocityTracker tracker = Track(Enumerable.Range(0, 40).Select(i => ((long)(1000 + (i * 8)), MathF.Round(300 + (speed * i * 8)))));
        (float x, float y) = tracker.Compute(1000 + (39 * 8) + 4);
        Assert.Equal(0, x);
        Assert.InRange(y, speed - 0.02f, speed + 0.02f);
    }

    [Fact]
    public void Velocity_IsTheSpeedAtTheEndOfTheDrag()
    {
        // 300 ms fast (2 dp/ms), then 100 ms slow (0.2 dp/ms): the finger was slow when it was lifted.
        List<(long, float)> samples = [];
        float y = 0;
        for (long t = 0; t <= 300; t += 8)
        {
            samples.Add((t, y));
            y += 16;
        }

        for (long t = 308; t <= 400; t += 8)
        {
            y += 1.6f;
            samples.Add((t, y));
        }

        (_, float v) = Track(samples).Compute(404);
        Assert.InRange(v, 0.15f, 0.3f);

        // And the other way round: a slow drag ending in a flick.
        samples.Clear();
        y = 0;
        for (long t = 0; t <= 300; t += 8)
        {
            samples.Add((t, y));
            y += 0.8f;
        }

        for (long t = 308; t <= 380; t += 8)
        {
            y += 20;
            samples.Add((t, y));
        }

        (_, v) = Track(samples).Compute(384);
        Assert.InRange(v, 2f, 2.6f);
    }

    [Fact]
    public void Velocity_OfAFingerThatStoppedBeforeTheLift_IsZero()
    {
        NTVelocityTracker tracker = Track(Enumerable.Range(0, 20).Select(i => ((long)(i * 8), i * 16f)));
        Assert.NotEqual(0, tracker.Compute(152 + 10).Y);
        Assert.Equal((0f, 0f), tracker.Compute(152 + NTVelocityTracker.StoppedAfter + 1));
    }

    [Fact]
    public void Velocity_OfASlowRelease_StartsAFling()
    {
        // 0.15 dp/ms (150 dp/s): a gentle push, above the minimum fling velocity (the previous threshold, 0.3, ignored it).
        NTVelocityTracker tracker = Track(Enumerable.Range(0, 30).Select(i => ((long)(i * 16), i * 2.4f)));
        (_, float v) = tracker.Compute((29 * 16) + 8);
        Assert.True(v >= NTFling.MinimumVelocity, $"{v}");
        NTFling fling = new(0, v);
        Assert.True(fling.Distance.Y > 5, $"{fling.Distance.Y}");
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Deceleration curve
    // -----------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0.15)]
    [InlineData(0.5)]
    [InlineData(1.5)]
    [InlineData(4)]
    [InlineData(-2)]
    public void Curve_StartsAtTheVelocity_SlowsDown_AndStops(double velocity)
    {
        NTFling fling = new(0, (float)velocity);
        Assert.Equal(0, fling.Offset(0).Y);
        Assert.InRange((fling.Offset(1).Y - fling.Offset(0).Y) / velocity, 0.99, 1.0);
        Assert.Equal(0, fling.Offset(100).X);
        double previous = 0;
        double previousSpeed = Math.Abs(velocity) + 1;
        for (double t = 0; t <= fling.Duration + 50; t += 4)
        {
            double offset = fling.Offset(t).Y;
            double speed = Math.Abs(fling.Velocity(t).Y);
            Assert.True(Math.Abs(offset) >= Math.Abs(previous), $"moves back at {t}");
            Assert.True(speed <= previousSpeed, $"speeds up at {t}");
            previous = offset;
            previousSpeed = speed;
        }

        Assert.Equal(fling.Distance.Y, fling.Offset(fling.Duration + 1000).Y);
        Assert.Equal(0, fling.Velocity(fling.Duration).Y);
        Assert.InRange(Math.Abs(fling.Velocity(fling.Duration - 0.01).Y), NTFling.StopVelocity, NTFling.StopVelocity + 0.001);
        Assert.True(fling.IsFinished(fling.Duration));
        Assert.False(fling.IsFinished(fling.Duration - 1));

        // About as far as the previous fling (velocity x 16 per 16 ms frame, x 0.95 per frame: 320 ms x velocity), a bit
        // shorter (the constant part of the deceleration ends it earlier).
        Assert.InRange(Math.Abs(fling.Distance.Y), Math.Abs(velocity) * 120, Math.Abs(velocity) * 330);
    }

    [Theory]
    [InlineData(0.3, 60)]
    [InlineData(1, 60)]
    [InlineData(3, 60)]
    [InlineData(0.3, 120)]
    [InlineData(3, 120)]
    [InlineData(1, 90)]
    public void Steps_FollowTheCurve_FrameByFrame(double velocity, int hz)
    {
        NTFling fling = new(0, (float)velocity);
        double frame = 1000.0 / hz;
        int total = 0;
        int frames = 0;
        double previous = 0;
        for (double t = frame; !fling.IsFinished(t - frame); t += frame)
        {
            (int dx, int dy) = fling.Step(t);
            Assert.Equal(0, dx);
            total += dy;
            frames++;

            // Each frame moves by the rounded advance of the curve: never more than a pixel away from it, never back.
            double ideal = fling.Offset(t).Y - previous;
            previous = fling.Offset(t).Y;
            Assert.True(Math.Abs(dy - ideal) <= 1, $"frame {frames}: {dy} for {ideal:F2}");
            Assert.True(dy >= 0);
        }

        Assert.Equal((int)Math.Round(fling.Distance.Y, MidpointRounding.AwayFromZero), total);
    }

    [Fact]
    public void Steps_OfALateOrRepeatedFrame_CatchUp()
    {
        NTFling fling = new(0, 2);
        (_, int a) = fling.Step(16);
        (_, int b) = fling.Step(16);
        (_, int c) = fling.Step(80);
        Assert.Equal(0, b);
        Assert.Equal((int)Math.Round(fling.Offset(80).Y), a + b + c);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(2)]
    [InlineData(5)]
    public void Tail_IsShort(double velocity)
    {
        // The time spent slower than a logical pixel per 60 Hz frame (2 to 3 device pixels on a phone): steps of one
        // logical pixel separated by frames without a step. The previous fling crept there for about 120 ms more.
        NTFling fling = new(0, (float)velocity);
        double slow = 0;
        for (double t = 0; t < fling.Duration; t += 1)
        {
            if (Math.Abs(fling.Velocity(t).Y) < 1 / 16.7)
            {
                slow++;
            }
        }

        Assert.True(slow <= 200, $"{slow} ms below a pixel per frame");
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Measurement: frame pacing of the previous timer fling and of the frame-driven one
    // -----------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The logical pixels shown at each display frame by the previous fling: a 16 ms timer (Handler.postDelayed, NSTimer:
    ///  at least 16 ms, here 16 to 18 ms) moving by velocity x 16 truncated to whole pixels, the velocity x 0.95 per tick,
    ///  until below 0.05 per ms; a frame shows what the ticks before it moved.
    /// </summary>
    private static List<int> TimerFling(double velocity, int hz, int seed)
    {
        Random random = new(seed);
        List<(double Time, int Step)> ticks = [];
        double time = 0;
        double rest = 0;
        while (Math.Abs(velocity) >= 0.05)
        {
            time += 16 + (random.NextDouble() * 2);
            rest += velocity * 16;
            int step = (int)rest;
            rest -= step;
            ticks.Add((time, step));
            velocity *= 0.95;
        }

        List<int> frames = [];
        double frame = 1000.0 / hz;
        int next = 0;
        for (double t = frame; next < ticks.Count; t += frame)
        {
            int moved = 0;
            while (next < ticks.Count && ticks[next].Time <= t)
            {
                moved += ticks[next++].Step;
            }

            frames.Add(moved);
        }

        return frames;
    }

    private static List<int> FrameFling(double velocity, int hz)
    {
        NTFling fling = new(0, (float)velocity);
        List<int> frames = [];
        double frame = 1000.0 / hz;
        for (double t = frame; !fling.IsFinished(t - frame); t += frame)
        {
            frames.Add(fling.Step(t).Y);
        }

        return frames;
    }

    /// <summary>
    ///  Unevenness: how far each frame's step is from the average of it and its neighbors (a smooth deceleration has
    ///  steps close to their neighbors; 0, 2, 0, 2 where 1, 1, 1, 1 would do shows as judder), over the frames moving
    ///  less than <paramref name="slowerThan"/> pixels (the slow end).
    /// </summary>
    private static (double Mean, int Max, int Frames) Judder(List<int> steps, int slowerThan)
    {
        double sum = 0;
        int max = 0;
        int count = 0;
        for (int i = 1; i < steps.Count - 1; i++)
        {
            if (steps[i - 1] + steps[i] + steps[i + 1] > 3 * slowerThan)
            {
                continue;
            }

            double average = (steps[i - 1] + steps[i] + steps[i + 1]) / 3.0;
            double off = Math.Abs(steps[i] - average);
            sum += off;
            max = Math.Max(max, Math.Abs(steps[i] - steps[i - 1]));
            count++;
        }

        return (count == 0 ? 0 : sum / count, max, count);
    }

    [Theory]
    [InlineData(0.4, 60)]
    [InlineData(0.4, 120)]
    [InlineData(2.5, 60)]
    [InlineData(2.5, 120)]
    public void Measure_FramePacing_TimerVersusFrameCallbacks(double velocity, int hz)
    {
        List<int> timer = TimerFling(velocity, hz, seed: 7);
        List<int> frames = FrameFling(velocity, hz);
        (double timerMean, int timerMax, int timerCount) = Judder(timer, 3);
        (double frameMean, int frameMax, int frameCount) = Judder(frames, 3);
        string report = $"fling {velocity} dp/ms at {hz} Hz: timer {timer.Count} frames, {timer.Sum()} px, slow end judder {timerMean:F2} (largest jump {timerMax}, {timerCount} frames); "
            + $"frame callbacks {frames.Count} frames, {frames.Sum()} px, judder {frameMean:F2} (largest jump {frameMax}, {frameCount} frames)";
        _output.WriteLine(report);
        Console.WriteLine(report);
        Console.WriteLine($"  timer:  {string.Join(" ", timer.TakeLast(40))}");
        Console.WriteLine($"  frames: {string.Join(" ", frames.TakeLast(40))}");

        // At the slow end, consecutive frames never differ by more than a pixel, and frames without a step are rare.
        Assert.True(frameMax <= 1, report);
        Assert.True(frameMean <= 0.4, report);
        if (hz > 60)
        {
            // A 16 ms timer against a 120 Hz display: two pixels, then nothing, then two pixels...
            Assert.True(frameMean < timerMean / 2, report);
        }
    }
}
