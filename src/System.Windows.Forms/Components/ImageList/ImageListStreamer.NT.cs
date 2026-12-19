// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

// The image list stream format, implemented in managed code. It is the format of the Windows ImageList_Write /
// ImageList_Read functions (ILP_DOWNLEVEL), which is what the "ImageStream" entries of .resx files contain after the
// "MSFt" + RLE wrapping done by ImageListStreamer:
//
//   ILHEAD (28 bytes, little endian, 2-byte packed)
//     ushort magic 'IL' (0x4C49), ushort version 0x0101, short cCurImage, short cMaxImage, short cGrow,
//     short cx, short cy, COLORREF clrBk, short flags (ILC_*), short overlays[4]
//   image bitmap: BITMAPFILEHEADER + BITMAPINFOHEADER (+ palette or bitfields) + DIB bits
//   mask bitmap (only when flags has ILC_MASK): a 1bpp DIB, set bits are transparent
//
// The images are tiles of cx x cy laid out in rows of (bitmap width / cx) columns: comctl32 v6 writes 4 columns,
// older versions a single row. Reading supports 1, 4, 8, 16, 24 and 32 bpp DIBs (BI_RGB and BI_BITFIELDS), the
// mask, and 32bpp alpha. Writing produces a 32bpp ARGB image bitmap (4 columns) plus a 1bpp mask, so streams written
// by WinForms-NT keep the alpha channel and remain readable by Windows. RLE-compressed DIBs and PNG/JPEG DIBs are not
// supported.
public sealed partial class ImageListStreamer
{
    private const ushort Magic = 'I' | ('L' << 8);
    private const ushort Version = 0x0101;
    private const int HeaderSize = 28;
    private const int TileColumns = 4;
    private const short ILC_MASK = 0x0001;

    /// <summary>The color depth read from the stream (when created from serialized data).</summary>
    internal ColorDepth? ColorDepth { get; private set; }

    internal static ImageList.NativeImageList? ReadImageList(Stream stream, out ColorDepth? colorDepth)
    {
        colorDepth = null;
        Span<byte> header = stackalloc byte[HeaderSize];
        if (stream.ReadAtLeast(header, HeaderSize, throwOnEndOfStream: false) < HeaderSize
            || BinaryPrimitives.ReadUInt16LittleEndian(header) != Magic)
        {
            return null;
        }

        int count = BinaryPrimitives.ReadInt16LittleEndian(header[4..]);
        int cx = BinaryPrimitives.ReadInt16LittleEndian(header[10..]);
        int cy = BinaryPrimitives.ReadInt16LittleEndian(header[12..]);
        short flags = BinaryPrimitives.ReadInt16LittleEndian(header[18..]);
        if (cx <= 0 || cy <= 0 || count < 0)
        {
            return null;
        }

        Dib? image = Dib.Read(stream);
        if (image is null)
        {
            return null;
        }

        Dib? mask = (flags & ILC_MASK) != 0 ? Dib.Read(stream) : null;
        colorDepth = (flags & 0xFE) switch
        {
            4 => Forms.ColorDepth.Depth4Bit,
            8 => Forms.ColorDepth.Depth8Bit,
            16 => Forms.ColorDepth.Depth16Bit,
            24 => Forms.ColorDepth.Depth24Bit,
            32 => Forms.ColorDepth.Depth32Bit,
            _ => image.BitCount switch
            {
                4 => Forms.ColorDepth.Depth4Bit,
                8 => Forms.ColorDepth.Depth8Bit,
                16 => Forms.ColorDepth.Depth16Bit,
                24 => Forms.ColorDepth.Depth24Bit,
                _ => Forms.ColorDepth.Depth32Bit,
            },
        };

        ImageList.NativeImageList list = new(new Size(cx, cy));
        for (int i = 0; i < 4; i++)
        {
            list.OverlayIndexes[i] = BinaryPrimitives.ReadInt16LittleEndian(header[(20 + i * 2)..]);
        }

        int columns = Math.Max(1, image.Width / cx);
        for (int i = 0; i < count; i++)
        {
            int x = (i % columns) * cx;
            int y = (i / columns) * cy;
            if (y + cy > image.Height)
            {
                break;
            }

            list.AddOwned(CreateTile(image, mask, x, y, cx, cy));
        }

        return list;
    }

    private static Bitmap CreateTile(Dib image, Dib? mask, int x0, int y0, int cx, int cy)
    {
        int[] pixels = new int[cx * cy];
        bool hasAlpha = false;
        for (int y = 0; y < cy; y++)
        {
            for (int x = 0; x < cx; x++)
            {
                uint argb = image.GetPixel(x0 + x, y0 + y);
                hasAlpha |= (argb >> 24) != 0;
                pixels[y * cx + x] = unchecked((int)argb);
            }
        }

        for (int i = 0; i < pixels.Length; i++)
        {
            int x = i % cx;
            int y = i / cx;
            bool transparent = mask is not null && (mask.GetPixel(x0 + x, y0 + y) & 0xFFFFFF) != 0;
            if (hasAlpha)
            {
                // 32bpp images carry their own transparency. Like comctl32, the mask is ignored.
                continue;
            }

            pixels[i] = transparent ? 0 : pixels[i] | unchecked((int)0xFF000000);
        }

        Bitmap bitmap = new(cx, cy, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, cx, cy), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < cy; y++)
            {
                Marshal.Copy(pixels, y * cx, data.Scan0 + y * data.Stride, cx);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    internal static void WriteImageList(Stream stream, ImageList.NativeImageList list, ColorDepth colorDepth)
    {
        int count = list.Count;
        int cx = list.ImageSize.Width;
        int cy = list.ImageSize.Height;
        int maxImages = Math.Max(TileColumns, (count + TileColumns - 1) / TileColumns * TileColumns);
        int rows = maxImages / TileColumns;
        int width = cx * TileColumns;
        int height = cy * rows;

        Span<byte> header = stackalloc byte[HeaderSize];
        BinaryPrimitives.WriteUInt16LittleEndian(header, Magic);
        BinaryPrimitives.WriteUInt16LittleEndian(header[2..], Version);
        BinaryPrimitives.WriteInt16LittleEndian(header[4..], (short)count);
        BinaryPrimitives.WriteInt16LittleEndian(header[6..], (short)maxImages);
        BinaryPrimitives.WriteInt16LittleEndian(header[8..], TileColumns);
        BinaryPrimitives.WriteInt16LittleEndian(header[10..], (short)cx);
        BinaryPrimitives.WriteInt16LittleEndian(header[12..], (short)cy);
        BinaryPrimitives.WriteUInt32LittleEndian(header[14..], 0xFFFFFFFF); // CLR_NONE
        BinaryPrimitives.WriteInt16LittleEndian(header[18..], (short)(ILC_MASK | (int)colorDepth));
        for (int i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(header[(20 + i * 2)..], list.OverlayIndexes[i]);
        }

        stream.Write(header);

        // Gather the ARGB pixels of the tiles (top-down).
        uint[] pixels = new uint[width * height];
        int[] row = new int[cx];
        for (int i = 0; i < count; i++)
        {
            Bitmap image = list[i];
            int x0 = (i % TileColumns) * cx;
            int y0 = (i / TileColumns) * cy;
            BitmapData data = image.LockBits(new Rectangle(0, 0, cx, cy), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < cy; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, cx);
                    for (int x = 0; x < cx; x++)
                    {
                        pixels[(y0 + y) * width + x0 + x] = unchecked((uint)row[x]);
                    }
                }
            }
            finally
            {
                image.UnlockBits(data);
            }
        }

        // Image: 32bpp, bottom-up.
        int stride32 = width * 4;
        byte[] bits = new byte[stride32 * height];
        for (int y = 0; y < height; y++)
        {
            Span<byte> line = bits.AsSpan((height - 1 - y) * stride32, stride32);
            for (int x = 0; x < width; x++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(line[(x * 4)..], pixels[y * width + x]);
            }
        }

        Dib.Write(stream, width, height, 32, [], bits);

        // Mask: 1bpp, bit set (white) = transparent, bottom-up.
        int stride1 = ((width + 31) / 32) * 4;
        byte[] maskBits = new byte[stride1 * height];
        for (int y = 0; y < height; y++)
        {
            int offset = (height - 1 - y) * stride1;
            for (int x = 0; x < width; x++)
            {
                if ((pixels[y * width + x] >> 24) == 0)
                {
                    maskBits[offset + x / 8] |= (byte)(0x80 >> (x % 8));
                }
            }
        }

        Dib.Write(stream, width, height, 1, [0x000000, 0xFFFFFF], maskBits);
    }

    /// <summary>A device independent bitmap read from a stream (BITMAPFILEHEADER + BITMAPINFO + bits).</summary>
    private sealed class Dib
    {
        private readonly byte[] _bits;
        private readonly uint[] _palette;
        private readonly int _stride;
        private readonly bool _bottomUp;
        private readonly uint _redMask;
        private readonly uint _greenMask;
        private readonly uint _blueMask;
        private readonly uint _alphaMask;

        private Dib(int width, int height, int bitCount, byte[] bits, uint[] palette, bool bottomUp, uint r, uint g, uint b, uint a)
        {
            Width = width;
            Height = height;
            BitCount = bitCount;
            _bits = bits;
            _palette = palette;
            _bottomUp = bottomUp;
            _stride = ((width * bitCount + 31) / 32) * 4;
            (_redMask, _greenMask, _blueMask, _alphaMask) = (r, g, b, a);
        }

        internal int Width { get; }

        internal int Height { get; }

        internal int BitCount { get; }

        internal static Dib? Read(Stream stream)
        {
            Span<byte> fileHeader = stackalloc byte[14];
            if (stream.ReadAtLeast(fileHeader, 14, throwOnEndOfStream: false) < 14 || fileHeader[0] != 'B' || fileHeader[1] != 'M')
            {
                return null;
            }

            int offBits = BinaryPrimitives.ReadInt32LittleEndian(fileHeader[10..]);
            Span<byte> sizeBytes = stackalloc byte[4];
            stream.ReadExactly(sizeBytes);
            int infoSize = BinaryPrimitives.ReadInt32LittleEndian(sizeBytes);
            if (infoSize < 40 || infoSize > 1024)
            {
                return null;
            }

            byte[] info = new byte[infoSize];
            sizeBytes.CopyTo(info);
            stream.ReadExactly(info, 4, infoSize - 4);
            int width = BinaryPrimitives.ReadInt32LittleEndian(info.AsSpan(4));
            int height = BinaryPrimitives.ReadInt32LittleEndian(info.AsSpan(8));
            int bitCount = BinaryPrimitives.ReadInt16LittleEndian(info.AsSpan(14));
            int compression = BinaryPrimitives.ReadInt32LittleEndian(info.AsSpan(16));
            int colorsUsed = BinaryPrimitives.ReadInt32LittleEndian(info.AsSpan(32));
            if (width <= 0 || height == 0 || compression is not (0 or 3) || bitCount is not (1 or 4 or 8 or 16 or 24 or 32))
            {
                return null;
            }

            int consumed = 14 + infoSize;
            uint r = 0, g = 0, b = 0, a = 0;
            if (bitCount == 16)
            {
                (r, g, b) = (0x7C00, 0x03E0, 0x001F);
            }
            else if (bitCount == 32)
            {
                (r, g, b, a) = (0x00FF0000, 0x0000FF00, 0x000000FF, 0xFF000000);
            }

            if (compression == 3)
            {
                if (infoSize >= 52)
                {
                    r = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(40));
                    g = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(44));
                    b = BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(48));
                    a = infoSize >= 56 ? BinaryPrimitives.ReadUInt32LittleEndian(info.AsSpan(52)) : 0;
                }
                else
                {
                    byte[] masks = new byte[12];
                    stream.ReadExactly(masks);
                    consumed += 12;
                    r = BinaryPrimitives.ReadUInt32LittleEndian(masks);
                    g = BinaryPrimitives.ReadUInt32LittleEndian(masks.AsSpan(4));
                    b = BinaryPrimitives.ReadUInt32LittleEndian(masks.AsSpan(8));
                }
            }

            uint[] palette = [];
            if (bitCount <= 8)
            {
                int entries = colorsUsed > 0 ? colorsUsed : 1 << bitCount;
                byte[] table = new byte[entries * 4];
                stream.ReadExactly(table);
                consumed += table.Length;
                palette = new uint[entries];
                for (int i = 0; i < entries; i++)
                {
                    palette[i] = BinaryPrimitives.ReadUInt32LittleEndian(table.AsSpan(i * 4)) & 0xFFFFFF;
                }
            }

            // Skip a gap before the bits, if the file header says so.
            if (offBits > consumed && offBits - consumed < 4096)
            {
                stream.ReadExactly(new byte[offBits - consumed]);
            }

            int absHeight = Math.Abs(height);
            int stride = ((width * bitCount + 31) / 32) * 4;
            byte[] bits = new byte[stride * absHeight];
            stream.ReadExactly(bits);
            return new Dib(width, absHeight, bitCount, bits, palette, height > 0, r, g, b, a);
        }

        /// <summary>The pixel at (x, y) (top-down) as ARGB; alpha is 0 unless the DIB has an alpha channel.</summary>
        internal uint GetPixel(int x, int y)
        {
            int line = (_bottomUp ? Height - 1 - y : y) * _stride;
            switch (BitCount)
            {
                case 1:
                    return Palette((_bits[line + x / 8] >> (7 - x % 8)) & 1);
                case 4:
                    return Palette((_bits[line + x / 2] >> (x % 2 == 0 ? 4 : 0)) & 0xF);
                case 8:
                    return Palette(_bits[line + x]);
                case 24:
                    {
                        int o = line + x * 3;
                        return (uint)(_bits[o + 2] << 16 | _bits[o + 1] << 8 | _bits[o]);
                    }

                case 16:
                    return FromMasks(BinaryPrimitives.ReadUInt16LittleEndian(_bits.AsSpan(line + x * 2)));
                default:
                    return FromMasks(BinaryPrimitives.ReadUInt32LittleEndian(_bits.AsSpan(line + x * 4)));
            }
        }

        private uint Palette(int index) => index < _palette.Length ? _palette[index] : 0;

        private uint FromMasks(uint value)
            => Channel(value, _alphaMask) << 24 | Channel(value, _redMask) << 16 | Channel(value, _greenMask) << 8 | Channel(value, _blueMask);

        private static uint Channel(uint value, uint mask)
        {
            if (mask == 0)
            {
                return 0;
            }

            int shift = Numerics.BitOperations.TrailingZeroCount(mask);
            uint max = mask >> shift;
            uint v = (value & mask) >> shift;
            return max == 255 ? v : (v * 255 + max / 2) / max;
        }

        internal static void Write(Stream stream, int width, int height, int bitCount, uint[] palette, byte[] bits)
        {
            int offBits = 14 + 40 + palette.Length * 4;
            Span<byte> header = stackalloc byte[54];
            header.Clear();
            header[0] = (byte)'B';
            header[1] = (byte)'M';
            BinaryPrimitives.WriteInt32LittleEndian(header[2..], offBits + bits.Length);
            BinaryPrimitives.WriteInt32LittleEndian(header[10..], offBits);
            BinaryPrimitives.WriteInt32LittleEndian(header[14..], 40);
            BinaryPrimitives.WriteInt32LittleEndian(header[18..], width);
            BinaryPrimitives.WriteInt32LittleEndian(header[22..], height);
            BinaryPrimitives.WriteInt16LittleEndian(header[26..], 1);
            BinaryPrimitives.WriteInt16LittleEndian(header[28..], (short)bitCount);
            BinaryPrimitives.WriteInt32LittleEndian(header[34..], bits.Length);
            BinaryPrimitives.WriteInt32LittleEndian(header[46..], palette.Length);
            stream.Write(header);
            Span<byte> entry = stackalloc byte[4];
            foreach (uint color in palette)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(entry, color);
                stream.Write(entry);
            }

            stream.Write(bits);
        }
    }
}
