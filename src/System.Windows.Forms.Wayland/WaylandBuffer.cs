// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  A wl_shm buffer: a memfd mapped into the process, a pool and one <c>wl_buffer</c> over it, 32 bits per pixel
///  (<c>ARGB8888</c>, premultiplied, for transparent surfaces; <c>XRGB8888</c> otherwise). <see cref="Busy"/> from the
///  commit that attached it until the compositor releases it; <see cref="Stale"/> is the part that changed on the window
///  since its pixels were last written (the frames presented in the other buffers), copied again before it is reused.
/// </summary>
internal sealed unsafe class WaylandBuffer : IDisposable
{
    /// <summary><c>WL_SHM_FORMAT_ARGB8888</c>.</summary>
    internal const uint FormatArgb8888 = 0;

    /// <summary><c>WL_SHM_FORMAT_XRGB8888</c>.</summary>
    internal const uint FormatXrgb8888 = 1;

    private readonly int _fd;
    private readonly nuint _length;
    private WlProxy? _pool;

    private WaylandBuffer(int width, int height, uint format, int fd, byte* data, nuint length, WlProxy pool, WlProxy buffer)
    {
        Width = width;
        Height = height;
        Format = format;
        _fd = fd;
        Data = data;
        _length = length;
        _pool = pool;
        Buffer = buffer;
        Stale = new Rectangle(0, 0, width, height);
        buffer.Handler = (opcode, _) =>
        {
            if (opcode == 0)
            {
                Busy = false;
                Released?.Invoke(this);
            }
        };
    }

    internal int Width { get; }

    internal int Height { get; }

    internal Size Size => new(Width, Height);

    internal uint Format { get; }

    internal byte* Data { get; }

    internal int Stride => Width * 4;

    internal WlProxy Buffer { get; }

    /// <summary>Whether the compositor holds the buffer (attached and not released yet).</summary>
    internal bool Busy { get; set; }

    /// <summary>The window pixels this buffer does not have yet (surface pixels).</summary>
    internal Rectangle Stale { get; set; }

    /// <summary>Called when the compositor releases the buffer.</summary>
    internal Action<WaylandBuffer>? Released { get; set; }

    /// <summary>Creates a buffer of <paramref name="width"/> by <paramref name="height"/> pixels, or <see langword="null"/> when the memory cannot be had.</summary>
    internal static WaylandBuffer? Create(WlProxy shm, int width, int height, uint format)
    {
        int stride = width * 4;
        nuint length = (nuint)((long)stride * height);
        int fd = LibC.memfd_create("winforms-nt-wayland", LibC.MFD_CLOEXEC | LibC.MFD_ALLOW_SEALING);
        if (fd < 0)
        {
            WaylandPlatform.Log($"memfd_create failed ({Marshal.GetLastSystemError()})");
            return null;
        }

        if (LibC.ftruncate(fd, (long)length) != 0)
        {
            LibC.close(fd);
            return null;
        }

        void* data = LibC.mmap(null, length, LibC.PROT_READ | LibC.PROT_WRITE, LibC.MAP_SHARED, fd, 0);
        if (data == (void*)-1)
        {
            LibC.close(fd);
            return null;
        }

        WlProxy pool = shm.Create(0 /* create_pool */, WlProtocols.Core.ShmPool, [Wl.NewId, Wl.Fd(fd), Wl.Int((int)length)]);
        WlProxy buffer = pool.Create(0 /* create_buffer */, WlProtocols.Core.Buffer, [Wl.NewId, Wl.Int(0), Wl.Int(width), Wl.Int(height), Wl.Int(stride), Wl.UInt(format)]);
        return new WaylandBuffer(width, height, format, fd, (byte*)data, length, pool, buffer);
    }

    /// <summary>The pixels as 32-bit values (BGRA bytes, the little-endian ARGB8888 of wl_shm).</summary>
    internal Span<uint> Pixels => new(Data, Width * Height);

    public void Dispose()
    {
        if (_pool is null)
        {
            return;
        }

        Buffer.Destroy(0 /* destroy */);
        _pool.Destroy(1 /* destroy */);
        _pool = null;
        LibC.munmap(Data, _length);
        LibC.close(_fd);
    }

    /// <summary>A pixel of a System.Drawing surface (straight ARGB) premultiplied by its alpha and <paramref name="opacity"/> (0 to 256).</summary>
    internal static uint Premultiply(uint argb, uint opacity)
    {
        uint a = ((argb >> 24) * opacity) >> 8;
        if (a == 0)
        {
            return 0;
        }

        if (a == 255)
        {
            return argb;
        }

        uint r = (((argb >> 16) & 0xFF) * a + 127) / 255;
        uint g = (((argb >> 8) & 0xFF) * a + 127) / 255;
        uint b = ((argb & 0xFF) * a + 127) / 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }
}
