// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>
///  The byte formats of the Windows clipboard and of OLE drag and drop (the content of the HGLOBALs), without native
///  calls: CF_UNICODETEXT, CF_HDROP (DROPFILES), CF_DIB/CF_DIBV5 (packed DIBs), "PNG", "HTML Format" (CF_HTML, UTF-8)
///  and "Rich Text Format".
/// </summary>
internal static class ClipboardFormats
{
    /// <summary>The registered format names.</summary>
    public const string PngName = "PNG";
    public const string HtmlName = "HTML Format";
    public const string RtfName = "Rich Text Format";

    // ---------------------------------------------------------------------------------------------------------
    // Text
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>CF_UNICODETEXT: UTF-16LE with a terminating null.</summary>
    public static byte[] EncodeUnicodeText(string text)
    {
        byte[] bytes = new byte[(text.Length + 1) * 2];
        Encoding.Unicode.GetBytes(text, bytes);
        return bytes;
    }

    /// <summary>The text of CF_UNICODETEXT data, up to the first null.</summary>
    public static string DecodeUnicodeText(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<char> chars = Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(data[..(data.Length & ~1)]);
        int end = chars.IndexOf('\0');
        return new string(end >= 0 ? chars[..end] : chars);
    }

    /// <summary>A null-terminated UTF-8 string (CF_HTML).</summary>
    public static byte[] EncodeUtf8(string text)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(text) + 1];
        Encoding.UTF8.GetBytes(text, bytes);
        return bytes;
    }

    public static string DecodeUtf8(ReadOnlySpan<byte> data)
    {
        int end = data.IndexOf((byte)0);
        return Encoding.UTF8.GetString(end >= 0 ? data[..end] : data);
    }

    /// <summary>A null-terminated 8-bit string (RTF is 7-bit text with escapes; other bytes are kept as Latin-1).</summary>
    public static byte[] EncodeAnsi(string text)
    {
        byte[] bytes = new byte[text.Length + 1];
        Encoding.Latin1.GetBytes(text, bytes);
        return bytes;
    }

    public static string DecodeAnsi(ReadOnlySpan<byte> data)
    {
        int end = data.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end >= 0 ? data[..end] : data);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Files
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  CF_HDROP: a DROPFILES header (pFiles = 20, pt = (0, 0), fNC = 0, fWide = 1) followed by the paths, each
    ///  null-terminated UTF-16, and a final null.
    /// </summary>
    public static byte[] EncodeFileDrop(IReadOnlyList<string> files)
    {
        const int header = 20;
        int chars = 1;
        foreach (string file in files)
        {
            chars += file.Length + 1;
        }

        byte[] data = new byte[header + chars * 2];
        BinaryPrimitives.WriteUInt32LittleEndian(data, header);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 1);
        int offset = header;
        foreach (string file in files)
        {
            offset += Encoding.Unicode.GetBytes(file, data.AsSpan(offset));
            offset += 2;
        }

        return data;
    }

    /// <summary>The paths of CF_HDROP data (wide or ANSI).</summary>
    public static string[] DecodeFileDrop(ReadOnlySpan<byte> data)
    {
        if (data.Length < 20)
        {
            return [];
        }

        int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
        bool wide = BinaryPrimitives.ReadInt32LittleEndian(data[16..]) != 0;
        if (offset < 0 || offset > data.Length)
        {
            return [];
        }

        List<string> files = [];
        ReadOnlySpan<byte> rest = data[offset..];
        while (true)
        {
            string file;
            if (wide)
            {
                ReadOnlySpan<char> chars = Runtime.InteropServices.MemoryMarshal.Cast<byte, char>(rest[..(rest.Length & ~1)]);
                int end = chars.IndexOf('\0');
                if (end <= 0)
                {
                    break;
                }

                file = new string(chars[..end]);
                rest = rest[((end + 1) * 2)..];
            }
            else
            {
                int end = rest.IndexOf((byte)0);
                if (end <= 0)
                {
                    break;
                }

                file = Encoding.Default.GetString(rest[..end]);
                rest = rest[(end + 1)..];
            }

            files.Add(file);
        }

        return [.. files];
    }

    // ---------------------------------------------------------------------------------------------------------
    // Images
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  CF_DIB: a BITMAPINFOHEADER and 24bpp bottom-up rows, the image composed over white. Applications that read
    ///  CF_DIB mostly ignore alpha (a 32bpp CF_DIB shows the color of transparent pixels), so the alpha version is
    ///  CF_DIBV5 and PNG.
    /// </summary>
    public static byte[] EncodeDib(int width, int height, ReadOnlySpan<byte> bgra)
    {
        int stride = (width * 3 + 3) & ~3;
        byte[] data = new byte[40 + stride * height];
        WriteInfoHeader(data, 40, width, height, 24, BI_RGB, stride * height);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = data.AsSpan(40 + (height - 1 - y) * stride);
            ReadOnlySpan<byte> source = bgra.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                int a = source[x * 4 + 3];
                for (int c = 0; c < 3; c++)
                {
                    // Over white: c * a / 255 + 255 - a, rounded.
                    row[x * 3 + c] = (byte)((source[x * 4 + c] * a + 255 * (255 - a) + 127) / 255);
                }
            }
        }

        return data;
    }

    /// <summary>
    ///  CF_DIBV5: a BITMAPV5HEADER (BI_BITFIELDS with the masks of BGRA, sRGB color space) and 32bpp bottom-up rows of
    ///  straight (not premultiplied) BGRA.
    /// </summary>
    public static byte[] EncodeDibV5(int width, int height, ReadOnlySpan<byte> bgra)
    {
        const int header = 124;
        int stride = width * 4;
        byte[] data = new byte[header + stride * height];
        WriteInfoHeader(data, header, width, height, 32, BI_BITFIELDS, stride * height);
        Span<byte> h = data;
        BinaryPrimitives.WriteUInt32LittleEndian(h[40..], 0x00FF0000);   // bV5RedMask
        BinaryPrimitives.WriteUInt32LittleEndian(h[44..], 0x0000FF00);   // bV5GreenMask
        BinaryPrimitives.WriteUInt32LittleEndian(h[48..], 0x000000FF);   // bV5BlueMask
        BinaryPrimitives.WriteUInt32LittleEndian(h[52..], 0xFF000000);   // bV5AlphaMask
        BinaryPrimitives.WriteUInt32LittleEndian(h[56..], 0x73524742);   // bV5CSType = LCS_sRGB ('sRGB')
        BinaryPrimitives.WriteUInt32LittleEndian(h[108..], 4);           // bV5Intent = LCS_GM_IMAGES
        for (int y = 0; y < height; y++)
        {
            bgra.Slice(y * stride, stride).CopyTo(data.AsSpan(header + (height - 1 - y) * stride));
        }

        return data;
    }

    private static void WriteInfoHeader(Span<byte> data, int size, int width, int height, ushort bitCount, uint compression, int imageSize)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(data, (uint)size);
        BinaryPrimitives.WriteInt32LittleEndian(data[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(data[8..], height);
        BinaryPrimitives.WriteUInt16LittleEndian(data[12..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(data[14..], bitCount);
        BinaryPrimitives.WriteUInt32LittleEndian(data[16..], compression);
        BinaryPrimitives.WriteUInt32LittleEndian(data[20..], (uint)imageSize);
    }

    /// <summary>
    ///  Reads a packed DIB (CF_DIB or CF_DIBV5): BITMAPINFOHEADER, V4 or V5 headers; 24 or 32 bits per pixel; BI_RGB or
    ///  BI_BITFIELDS; bottom-up or top-down. Returns top-down straight BGRA. A 32bpp image whose alpha is 0 everywhere
    ///  (BI_RGB, where the fourth byte is unused, or no alpha mask) is opaque.
    /// </summary>
    public static bool TryDecodeDib(ReadOnlySpan<byte> data, out int width, out int height, out byte[] bgra)
    {
        width = 0;
        height = 0;
        bgra = [];
        if (data.Length < 40)
        {
            return false;
        }

        int headerSize = (int)BinaryPrimitives.ReadUInt32LittleEndian(data);
        width = BinaryPrimitives.ReadInt32LittleEndian(data[4..]);
        int rawHeight = BinaryPrimitives.ReadInt32LittleEndian(data[8..]);
        int bitCount = BinaryPrimitives.ReadUInt16LittleEndian(data[14..]);
        uint compression = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        uint colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(data[32..]);
        bool topDown = rawHeight < 0;
        height = Math.Abs(rawHeight);
        if (headerSize < 40 || headerSize > data.Length || width <= 0 || height <= 0 || width > 32768 || height > 32768
            || bitCount is not (24 or 32) || compression is not (BI_RGB or BI_BITFIELDS))
        {
            return false;
        }

        uint redMask = 0x00FF0000;
        uint greenMask = 0x0000FF00;
        uint blueMask = 0x000000FF;
        uint alphaMask = 0;
        int offset = headerSize;
        if (compression == BI_BITFIELDS)
        {
            if (bitCount != 32)
            {
                return false;
            }

            ReadOnlySpan<byte> masks;
            if (headerSize >= 56)
            {
                masks = data[40..];
            }
            else
            {
                // BITMAPINFOHEADER: three DWORD masks follow the header.
                if (data.Length < headerSize + 12)
                {
                    return false;
                }

                masks = data[headerSize..];
                offset += 12;
            }

            redMask = BinaryPrimitives.ReadUInt32LittleEndian(masks);
            greenMask = BinaryPrimitives.ReadUInt32LittleEndian(masks[4..]);
            blueMask = BinaryPrimitives.ReadUInt32LittleEndian(masks[8..]);
            alphaMask = headerSize >= 56 ? BinaryPrimitives.ReadUInt32LittleEndian(masks[12..]) : 0;
        }
        else if (bitCount == 32)
        {
            alphaMask = 0xFF000000;
        }

        offset += (int)Math.Min(colorsUsed, 256) * 4;
        int stride = ((width * bitCount + 31) / 32) * 4;
        if ((long)offset + (long)stride * height > data.Length)
        {
            return false;
        }

        bgra = new byte[width * height * 4];
        bool anyAlpha = false;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> row = data.Slice(offset + (topDown ? y : height - 1 - y) * stride, stride);
            Span<byte> target = bgra.AsSpan(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                if (bitCount == 24)
                {
                    target[x * 4] = row[x * 3];
                    target[x * 4 + 1] = row[x * 3 + 1];
                    target[x * 4 + 2] = row[x * 3 + 2];
                    target[x * 4 + 3] = 255;
                    continue;
                }

                uint pixel = BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);
                target[x * 4] = Extract(pixel, blueMask);
                target[x * 4 + 1] = Extract(pixel, greenMask);
                target[x * 4 + 2] = Extract(pixel, redMask);
                byte alpha = alphaMask == 0 ? (byte)255 : Extract(pixel, alphaMask);
                target[x * 4 + 3] = alpha;
                anyAlpha |= alpha != 0;
            }
        }

        if (bitCount == 32 && !anyAlpha)
        {
            for (int i = 3; i < bgra.Length; i += 4)
            {
                bgra[i] = 255;
            }
        }

        return true;
    }

    /// <summary>The 8-bit value of the bits of <paramref name="mask"/> in <paramref name="pixel"/>.</summary>
    private static byte Extract(uint pixel, uint mask)
    {
        if (mask == 0)
        {
            return 0;
        }

        int shift = Numerics.BitOperations.TrailingZeroCount(mask);
        uint max = mask >> shift;
        uint value = (pixel & mask) >> shift;
        return max == 255 ? (byte)value : (byte)((value * 255 + max / 2) / max);
    }

    /// <summary>Decodes an image (PNG, or any format SDM reads) into top-down straight BGRA.</summary>
    public static unsafe bool TryDecodeImage(byte[] encoded, out int width, out int height, out byte[] bgra)
    {
        width = 0;
        height = 0;
        bgra = [];
        try
        {
            using Bitmap bitmap = new(new MemoryStream(encoded));
            width = bitmap.Width;
            height = bitmap.Height;
            bgra = ReadPixels(bitmap);
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>The top-down straight BGRA pixels of a bitmap.</summary>
    public static unsafe byte[] ReadPixels(Bitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        byte[] bgra = new byte[width * height * 4];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                new ReadOnlySpan<byte>((byte*)data.Scan0 + (long)y * data.Stride, width * 4).CopyTo(bgra.AsSpan(y * width * 4));
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bgra;
    }

    /// <summary>A 32bpp ARGB bitmap of top-down straight BGRA pixels.</summary>
    public static unsafe Bitmap CreateBitmap(int width, int height, ReadOnlySpan<byte> bgra)
    {
        Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                bgra.Slice(y * width * 4, width * 4).CopyTo(new Span<byte>((byte*)data.Scan0 + (long)y * data.Stride, width * 4));
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return bitmap;
    }

    /// <summary>PNG bytes of top-down straight BGRA pixels.</summary>
    public static byte[] EncodePng(int width, int height, ReadOnlySpan<byte> bgra)
    {
        using Bitmap bitmap = CreateBitmap(width, height, bgra);
        using MemoryStream stream = new();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    /// <summary>PNG bytes of a packed DIB, or <see langword="null"/>.</summary>
    public static byte[]? DibToPng(ReadOnlySpan<byte> dib)
        => TryDecodeDib(dib, out int width, out int height, out byte[] bgra) ? EncodePng(width, height, bgra) : null;

    // ---------------------------------------------------------------------------------------------------------
    // Content <-> formats
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The clipboard formats of a content, best first, each with its encoder (run when another application asks for
    ///  the format): text, files, the image as PNG, CF_DIBV5 and CF_DIB, HTML, RTF.
    /// </summary>
    public static List<(ushort Format, Func<byte[]> Encode)> GetFormats(PlatformDataContent content, RegisteredFormats ids)
    {
        List<(ushort, Func<byte[]>)> formats = [];
        if (content.Text is { } text)
        {
            formats.Add((CF_UNICODETEXT, () => EncodeUnicodeText(text)));
        }

        if (content.Files is { Count: > 0 } files)
        {
            formats.Add((CF_HDROP, () => EncodeFileDrop(files)));
        }

        if (content.Png is { } png)
        {
            Lazy<(int Width, int Height, byte[] Pixels)?> pixels = new(() => TryDecodeImage(png, out int w, out int h, out byte[] p) ? (w, h, p) : null);
            if (ids.Png != 0)
            {
                formats.Add((ids.Png, () => png));
            }

            formats.Add((CF_DIBV5, () => pixels.Value is { } v ? EncodeDibV5(v.Width, v.Height, v.Pixels) : []));
            formats.Add((CF_DIB, () => pixels.Value is { } v ? EncodeDib(v.Width, v.Height, v.Pixels) : []));
        }

        if (content.Html is { } html && ids.Html != 0)
        {
            formats.Add((ids.Html, () => EncodeUtf8(html)));
        }

        if (content.Rtf is { } rtf && ids.Rtf != 0)
        {
            formats.Add((ids.Rtf, () => EncodeAnsi(rtf)));
        }

        return formats;
    }

    /// <summary>Reads the formats WinForms-NT understands from a clipboard or a dragged data object.</summary>
    public static PlatformDataContent Read(IClipboardFormatSource source, RegisteredFormats ids, bool includeImage = true)
    {
        string? text = source.Get(CF_UNICODETEXT) is { } t ? DecodeUnicodeText(t) : null;
        string[]? files = source.Get(CF_HDROP) is { } f && DecodeFileDrop(f) is { Length: > 0 } list ? list : null;
        string? html = ids.Html != 0 && source.Get(ids.Html) is { } h ? DecodeUtf8(h) : null;
        string? rtf = ids.Rtf != 0 && source.Get(ids.Rtf) is { } r ? DecodeAnsi(r) : null;
        return new PlatformDataContent
        {
            Text = text,
            Files = files,
            Html = html,
            Rtf = rtf,
            Png = includeImage ? ReadImage(source, ids) : null,
        };
    }

    /// <summary>The image of a clipboard as PNG: the PNG format, else CF_DIBV5, else CF_DIB.</summary>
    public static byte[]? ReadImage(IClipboardFormatSource source, RegisteredFormats ids)
    {
        if (ids.Png != 0 && source.Get(ids.Png) is { Length: > 0 } png)
        {
            return png;
        }

        if (source.Get(CF_DIBV5) is { } v5 && DibToPng(v5) is { } fromV5)
        {
            return fromV5;
        }

        return source.Get(CF_DIB) is { } dib ? DibToPng(dib) : null;
    }
}

/// <summary>The identifiers of the registered clipboard formats (RegisterClipboardFormat), 0 when unknown.</summary>
internal readonly record struct RegisteredFormats(ushort Png, ushort Html, ushort Rtf);

/// <summary>A source of clipboard data: the clipboard, or the data object of a drag.</summary>
internal interface IClipboardFormatSource
{
    /// <summary>The bytes of <paramref name="format"/> (TYMED_HGLOBAL), or <see langword="null"/> when it is not available.</summary>
    byte[]? Get(ushort format);
}
