// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform;
using Xunit.Abstractions;
using static System.Windows.Forms.Tests.Modern.MediaPlayerTests;

namespace System.Windows.Forms.Tests.Modern;

/// <summary>
///  The CPU frame path (docs/MEDIA.md, Frames): <see cref="PlatformVideoFramePool"/> (reuse rules, the frame held for
///  drawing), the bitmap over a pooled frame's memory; and, with <c>WINFORMS_NT_MEDIA_BENCH=1</c>, the measurements of
///  the old and the new path (WINFORMS_NT_MEDIA_BENCH_CLIP adds a GStreamer run of a clip).
/// </summary>
public class MediaFramePathTests(ITestOutputHelper output) : HeadlessTest
{
    [Fact]
    public void Pool_ReusesOnlyFreeBuffers()
    {
        PlatformVideoFramePool pool = new(capacity: 3);
        byte[] a = pool.Rent(4, 2);
        Assert.Equal(32, a.Length);
        PlatformVideoFrame first = pool.Publish(a, 4, 2, TimeSpan.Zero, 1);
        Assert.Same(pool, first.Pool);

        // The current frame is not handed out; the held one neither.
        byte[] b = pool.Rent(4, 2);
        Assert.NotSame(a, b);
        pool.Hold(first);
        PlatformVideoFrame second = pool.Publish(b, 4, 2, TimeSpan.Zero, 2);
        byte[] c = pool.Rent(4, 2);
        Assert.NotSame(a, c);
        Assert.NotSame(b, c);
        pool.Publish(c, 4, 2, TimeSpan.Zero, 3);
        Assert.Equal(3, pool.Allocated);

        // a is held, c current: b is free again.
        Assert.Same(b, pool.Rent(4, 2));

        // Holding another frame frees a; a buffer given back is free.
        pool.Hold(second);
        pool.Return(b);
        byte[] d = pool.Rent(4, 2);
        Assert.True(ReferenceEquals(d, a) || ReferenceEquals(d, b));

        // A full pool still rents (an extra buffer, not kept); another size starts over.
        byte[] extra1 = pool.Rent(4, 2), extra2 = pool.Rent(4, 2);
        Assert.Equal(3, pool.Allocated);
        Assert.NotSame(extra1, extra2);
        Assert.Equal(8 * 4 * 4, pool.Rent(8, 4).Length);
        Assert.Equal(1, pool.Allocated);
    }

    [Fact]
    public unsafe void CopyBgra_CopiesRows_AndSetsAlpha()
    {
        byte[] source = new byte[3 * 8]; // 2 x 3 pixels, stride 8 (no padding) ...
        for (int i = 0; i < source.Length; i++)
        {
            source[i] = (byte)i;
        }

        byte[] target = new byte[2 * 3 * 4];
        fixed (byte* s = source)
        {
            PlatformVideoFramePool.CopyBgra(s, 8, target, 2, 3, setAlpha: true);
        }

        Assert.Equal([0, 1, 2, 255, 4, 5, 6, 255, 8, 9, 10, 255], target[..12]);

        // ... and a padded stride: 12 bytes per row, 8 used.
        byte[] padded = new byte[3 * 12];
        for (int i = 0; i < padded.Length; i++)
        {
            padded[i] = (byte)i;
        }

        fixed (byte* s = padded)
        {
            PlatformVideoFramePool.CopyBgra(s, 12, target, 2, 3, setAlpha: false);
        }

        Assert.Equal([12, 13, 14, 15, 16, 17, 18, 19], target[8..16]);
        byte[] many = new byte[4 * 100];
        PlatformVideoFramePool.SetOpaque(many);
        Assert.All(Enumerable.Range(0, 100), p => Assert.Equal(255, many[(p * 4) + 3]));
    }

    [Fact]
    public void Player_DrawsPooledFramesWithoutCopies()
    {
        HeadlessMediaPlaybackAlias media = new() { ManualClock = true };
        using MediaPlayer player = new() { Backend = media.Backend };
        player.Open("headless://video?duration=2&width=64&height=48&fps=10");
        WaitFor(() => player.IsOpen);
        Bitmap first = player.CurrentFrameBitmap!;
        PlatformVideoFrame frame = media.Backend.Players[0].CurrentFrame!;
        Assert.NotNull(frame.Pool);

        // The bitmap is over the frame's memory: a change of the buffer shows in it.
        Assert.Equal(Color.FromArgb(255, 255, 0, 0), first.GetPixel(2, 2));
        frame.Pixels[((2 * 64) + 2) * 4] = 255; // blue byte of (2, 2)
        Assert.Equal(Color.FromArgb(255, 255, 0, 255), first.GetPixel(2, 2));

        // New frames reuse a few buffers and their bitmaps.
        player.Play();
        HashSet<Bitmap> bitmaps = [];
        for (int i = 0; i < 15; i++)
        {
            media.Backend.Advance(TimeSpan.FromSeconds(0.1));
            DoEvents();
            bitmaps.Add(player.CurrentFrameBitmap!);
        }

        Assert.InRange(bitmaps.Count, 2, 4);
    }

    /// <summary>The headless backend under another name (the type is used by the other tests' static imports).</summary>
    private sealed class HeadlessMediaPlaybackAlias
    {
        public System.Windows.Forms.Platform.Headless.HeadlessMediaPlayback Backend { get; } = new();

        public bool ManualClock
        {
            set => Backend.ManualClock = value;
        }
    }

    // -----------------------------------------------------------------------------------------------------------------
    // Measurements (opt-in)
    // -----------------------------------------------------------------------------------------------------------------

    [SkippableFact]
    public unsafe void Measure_OldAndNewFramePath()
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_MEDIA_BENCH") != "1")
        {
            throw new SkipException("Set WINFORMS_NT_MEDIA_BENCH=1 to run the measurement.");
        }

        foreach ((int width, int height) in new[] { (640, 360), (1280, 720), (1920, 1080) })
        {
            const int Frames = 240;
            int stride = (width * 4) + 64; // a decoder's padded rows
            byte[] decoded = GC.AllocateUninitializedArray<byte>(stride * height, pinned: true);
            Random.Shared.NextBytes(decoded);
            byte* source = (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(decoded));

            // Old: a new array per frame, a per-pixel loop setting alpha, then LockBits and a copy into the player's bitmap.
            using Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
            (double oldMs, long oldBytes, int oldGc) = Run(Frames, () =>
            {
                byte[] pixels = GC.AllocateUninitializedArray<byte>(width * height * 4);
                fixed (byte* target = pixels)
                {
                    for (int y = 0; y < height; y++)
                    {
                        uint* src = (uint*)(source + ((long)y * stride));
                        uint* dst = (uint*)(target + ((long)y * width * 4));
                        for (int x = 0; x < width; x++)
                        {
                            dst[x] = src[x] | 0xFF000000u;
                        }
                    }
                }

                BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                bitmap.UnlockBits(data);
            });

            // New: a pooled pinned buffer, block row copies (alpha set with vector instructions: Media Foundation,
            // AVFoundation; GStreamer gets BGRA and skips it), drawn through a bitmap over the buffer (no copy).
            PlatformVideoFramePool pool = new();
            Dictionary<byte[], Bitmap> wrappers = new(ReferenceEqualityComparer.Instance);
            long sequence = 0;
            (double newMs, long newBytes, int newGc) = Run(Frames, () =>
            {
                byte[] pixels = pool.Rent(width, height);
                PlatformVideoFramePool.CopyBgra(source, stride, pixels, width, height, setAlpha: true);
                PlatformVideoFrame frame = pool.Publish(pixels, width, height, TimeSpan.Zero, ++sequence);
                pool.Hold(frame);
                if (!wrappers.ContainsKey(pixels))
                {
                    wrappers[pixels] = new Bitmap(width, height, width * 4, PixelFormat.Format32bppArgb, (nint)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(pixels)));
                }
            });
            (double bgraMs, _, _) = Run(Frames, () =>
            {
                byte[] pixels = pool.Rent(width, height);
                PlatformVideoFramePool.CopyBgra(source, stride, pixels, width, height, setAlpha: false);
                pool.Hold(pool.Publish(pixels, width, height, TimeSpan.Zero, ++sequence));
            });

            foreach (Bitmap wrapper in wrappers.Values)
            {
                wrapper.Dispose();
            }

            output.WriteLine($"{width}x{height}: old {oldMs:0.000} ms/frame, {oldBytes / Frames / 1024} KB allocated/frame, {oldGc} GCs | "
                + $"new {newMs:0.000} ms/frame (BGRA source: {bgraMs:0.000}), {newBytes / Frames / 1024} KB/frame, {newGc} GCs");
            File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "media-bench.txt"),
                $"{width}x{height}\told {oldMs:0.000} ms {oldBytes / Frames / 1024} KB {oldGc} GC\tnew {newMs:0.000} ms (BGRA {bgraMs:0.000}) {newBytes / Frames / 1024} KB {newGc} GC\n");
        }
    }

    private static (double MsPerFrame, long Bytes, int Collections) Run(int frames, Action frame)
    {
        for (int i = 0; i < 10; i++)
        {
            frame(); // warm up
        }

        GC.Collect();
        int collections = GC.CollectionCount(0);
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        Stopwatch watch = Stopwatch.StartNew();
        for (int i = 0; i < frames; i++)
        {
            frame();
        }

        watch.Stop();
        return (watch.Elapsed.TotalMilliseconds / frames, GC.GetAllocatedBytesForCurrentThread() - bytes, GC.CollectionCount(0) - collections);
    }

    [SkippableFact]
    public void Measure_GStreamerClip()
    {
        if (Environment.GetEnvironmentVariable("WINFORMS_NT_MEDIA_BENCH_CLIP") is not { Length: > 0 } clip || !OperatingSystem.IsLinux())
        {
            throw new SkipException("Linux only: set WINFORMS_NT_MEDIA_BENCH_CLIP to a clip to run the measurement.");
        }

        // A clip played to its end through MediaPlayer, each new frame drawn as MediaPlayerView does (scaled to 960 x 540).
        IPlatformMediaPlayback backend = new System.Windows.Forms.Platform.Linux.GStreamerMediaPlayback();
        using MediaPlayer player = new() { Backend = backend };
        player.Open(clip);
        WaitFor(() => player.State != MediaPlayerState.Opening, 30000);
        Assert.True(player.LastError is null, player.LastError?.Message);
        using Bitmap target = new(960, 540, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(target);
        int frames = 0;
        long last = -1;
        bool ended = false;
        player.MediaEnded += (s, e) => ended = true;
        TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime;
        long allocated = GC.GetTotalAllocatedBytes();
        int collections = GC.CollectionCount(0);
        Stopwatch watch = Stopwatch.StartNew();
        player.Play();
        while (!ended && watch.Elapsed < TimeSpan.FromSeconds(60))
        {
            DoEvents();
            if (player.CurrentFrameSequence != last && player.CurrentFrameBitmap is { } frame)
            {
                last = player.CurrentFrameSequence;
                g.DrawImage(frame, new Rectangle(0, 0, 960, 540));
                frames++;
            }

            Thread.Sleep(1);
        }

        TimeSpan used = Process.GetCurrentProcess().TotalProcessorTime - cpu;
        string line = $"{Path.GetFileName(clip)} {player.NaturalVideoWidth}x{player.NaturalVideoHeight}: {frames} frames in {watch.Elapsed.TotalSeconds:0.0} s, "
            + $"{used.TotalMilliseconds / Math.Max(1, frames):0.00} ms CPU/frame (process), {(GC.GetTotalAllocatedBytes() - allocated) / Math.Max(1, frames) / 1024} KB allocated/frame, "
            + $"{GC.CollectionCount(0) - collections} GCs";
        output.WriteLine(line);
        File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "media-bench.txt"), line + "\n");
    }
}
