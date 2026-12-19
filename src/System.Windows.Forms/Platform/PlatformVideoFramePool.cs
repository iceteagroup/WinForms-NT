// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform;

/// <summary>
///  Reusable frame buffers of a player (docs/MEDIA.md, Frames): a backend rents a buffer, writes a decoded frame
///  straight into it and publishes it; the buffers are pinned (the pinned object heap), so that
///  <see cref="MediaPlayer"/> draws them through a bitmap over the same memory instead of copying each frame. A buffer
///  is reused only when it is neither the current frame nor the frame the player holds for drawing, so a frame never
///  changes while it is drawn. Thread safe.
/// </summary>
public sealed class PlatformVideoFramePool
{
    private readonly object _lock = new();
    private readonly List<byte[]> _buffers = new();
    private readonly int _capacity;
    private byte[]? _current;
    private byte[]? _held;
    private readonly HashSet<byte[]> _rented = new(ReferenceEqualityComparer.Instance);
    private int _width;
    private int _height;

    /// <summary>Initializes a new instance of the <see cref="PlatformVideoFramePool"/> class.</summary>
    /// <param name="capacity">The number of buffers kept (at least 3: the current frame, the held one, the one being written).</param>
    public PlatformVideoFramePool(int capacity = 4) => _capacity = Math.Max(3, capacity);

    /// <summary>Gets the number of buffers allocated for the current size (tests).</summary>
    public int Allocated
    {
        get
        {
            lock (_lock)
            {
                return _buffers.Count;
            }
        }
    }

    /// <summary>
    ///  Rents a pinned buffer of <paramref name="width"/> x <paramref name="height"/> BGRA pixels (rows without
    ///  padding) to write a frame into; publish it with <see cref="Publish"/> or give it back with <see cref="Return"/>.
    /// </summary>
    public byte[] Rent(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        lock (_lock)
        {
            if (width != _width || height != _height)
            {
                // Another size: the old buffers go (the current and the held ones stay alive through their frames).
                _buffers.Clear();
                _rented.Clear();
                _width = width;
                _height = height;
            }

            foreach (byte[] buffer in _buffers)
            {
                if (!ReferenceEquals(buffer, _current) && !ReferenceEquals(buffer, _held) && !_rented.Contains(buffer))
                {
                    _rented.Add(buffer);
                    return buffer;
                }
            }

            byte[] created = GC.AllocateUninitializedArray<byte>(width * height * 4, pinned: true);
            if (_buffers.Count < _capacity)
            {
                _buffers.Add(created);
                _rented.Add(created);
            }

            return created;
        }
    }

    /// <summary>Gives back a rented buffer that was not published.</summary>
    public void Return(byte[] buffer)
    {
        lock (_lock)
        {
            _rented.Remove(buffer);
        }
    }

    /// <summary>Publishes a rented buffer as the current frame (the previous current one becomes free unless held).</summary>
    public PlatformVideoFrame Publish(byte[] buffer, int width, int height, TimeSpan time, long sequence)
    {
        PlatformVideoFrame frame = new(buffer, width, height, time, sequence) { Pool = this };
        lock (_lock)
        {
            _rented.Remove(buffer);
            _current = buffer;
        }

        return frame;
    }

    /// <summary>
    ///  Marks <paramref name="frame"/> as the one being drawn: its buffer is not reused until another frame is held
    ///  (the player holds the frame it draws).
    /// </summary>
    public void Hold(PlatformVideoFrame? frame)
    {
        lock (_lock)
        {
            _held = frame?.Pool == this ? frame.Pixels : null;
        }
    }

    /// <summary>
    ///  Copies BGRA (or BGRx) rows of <paramref name="width"/> pixels from <paramref name="source"/> (rows
    ///  <paramref name="sourceStride"/> bytes apart) into <paramref name="target"/> (rows without padding): one block
    ///  copy when the strides match, else one per row; with <paramref name="setAlpha"/>, the alpha bytes are then set to
    ///  255 with vector instructions (for BGRx sources).
    /// </summary>
    public static unsafe void CopyBgra(byte* source, int sourceStride, byte[] target, int width, int height, bool setAlpha)
    {
        ArgumentNullException.ThrowIfNull(target);
        int rowBytes = width * 4;
        if ((long)rowBytes * height > target.Length)
        {
            throw new ArgumentException("The target is smaller than the frame.", nameof(target));
        }

        fixed (byte* destination = target)
        {
            if (sourceStride == rowBytes)
            {
                Buffer.MemoryCopy(source, destination, target.Length, (long)rowBytes * height);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Buffer.MemoryCopy(source + ((long)y * sourceStride), destination + ((long)y * rowBytes), rowBytes, rowBytes);
                }
            }
        }

        if (setAlpha)
        {
            SetOpaque(target.AsSpan(0, rowBytes * height));
        }
    }

    /// <summary>Sets the alpha byte of every BGRA pixel to 255 (vector instructions where available).</summary>
    public static void SetOpaque(Span<byte> pixels)
    {
        Span<uint> words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(pixels);
        int i = 0;
        if (System.Numerics.Vector.IsHardwareAccelerated && words.Length >= System.Numerics.Vector<uint>.Count)
        {
            System.Numerics.Vector<uint> alpha = new(0xFF000000u);
            Span<System.Numerics.Vector<uint>> vectors = System.Runtime.InteropServices.MemoryMarshal.Cast<uint, System.Numerics.Vector<uint>>(words);
            for (int v = 0; v < vectors.Length; v++)
            {
                vectors[v] |= alpha;
            }

            i = vectors.Length * System.Numerics.Vector<uint>.Count;
        }

        for (; i < words.Length; i++)
        {
            words[i] |= 0xFF000000u;
        }
    }

    /// <summary>Forgets every buffer (the media closed).</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _buffers.Clear();
            _rented.Clear();
            _current = null;
            _held = null;
            _width = _height = 0;
        }
    }
}
