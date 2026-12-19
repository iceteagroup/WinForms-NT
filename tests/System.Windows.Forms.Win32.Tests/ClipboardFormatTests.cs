// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Win32.Tests;

public class ClipboardFormatTests
{
    private static readonly RegisteredFormats s_ids = new(0xC100, 0xC101, 0xC102);

    [Fact]
    public void UnicodeText_RoundTrips_WithTerminator()
    {
        byte[] data = ClipboardFormats.EncodeUnicodeText("héllo 😀");
        Assert.Equal(("héllo 😀".Length + 1) * 2, data.Length);
        Assert.Equal(0, data[^1]);
        Assert.Equal(0, data[^2]);
        Assert.Equal("héllo 😀", ClipboardFormats.DecodeUnicodeText(data));

        // Applications may give a larger HGLOBAL (GlobalSize rounds up) or no terminator.
        Assert.Equal("ab", ClipboardFormats.DecodeUnicodeText([.. Encoding.Unicode.GetBytes("ab"), 0, 0, 0x41, 0, 0x42]));
        Assert.Equal("ab", ClipboardFormats.DecodeUnicodeText(Encoding.Unicode.GetBytes("ab")));
    }

    [Fact]
    public void FileDrop_IsADropFilesStructure()
    {
        string[] files = [@"C:\Users\me\a.txt", @"D:\data\ünïcode.png"];
        byte[] data = ClipboardFormats.EncodeFileDrop(files);

        // DROPFILES: pFiles = 20, pt = (0, 0), fNC = 0, fWide = 1; then the paths and a double null.
        Assert.Equal(20u, BinaryPrimitives.ReadUInt32LittleEndian(data));
        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(4)));
        Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(12)));
        Assert.Equal(1, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(16)));
        Assert.Equal(20 + (files[0].Length + 1 + files[1].Length + 1 + 1) * 2, data.Length);
        Assert.Equal(files, ClipboardFormats.DecodeFileDrop(data));
    }

    [Fact]
    public void FileDrop_DecodesAnsiLists()
    {
        byte[] header = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(header, 20);
        byte[] data = [.. header, .. Encoding.ASCII.GetBytes("C:\\a.txt"), 0, .. Encoding.ASCII.GetBytes("C:\\b.txt"), 0, 0];
        Assert.Equal([@"C:\a.txt", @"C:\b.txt"], ClipboardFormats.DecodeFileDrop(data));
        Assert.Empty(ClipboardFormats.DecodeFileDrop([1, 2, 3]));
    }

    [Fact]
    public void Html_IsUtf8_AndRtfIs8Bit()
    {
        string html = "Version:0.9\r\nStartHTML:-1\r\n<b>ünï</b>";
        byte[] data = ClipboardFormats.EncodeUtf8(html);
        Assert.Equal(Encoding.UTF8.GetByteCount(html) + 1, data.Length);
        Assert.Equal(html, ClipboardFormats.DecodeUtf8(data));

        string rtf = @"{\rtf1\ansi caf\'e9}";
        Assert.Equal(rtf, ClipboardFormats.DecodeAnsi(ClipboardFormats.EncodeAnsi(rtf)));
    }

    private static byte[] TestPixels(int width, int height)
    {
        byte[] bgra = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                bgra[i] = (byte)(x * 40);       // B
                bgra[i + 1] = (byte)(y * 60);   // G
                bgra[i + 2] = 200;              // R
                bgra[i + 3] = (byte)(x == 0 ? 0 : x == 1 ? 128 : 255);
            }
        }

        return bgra;
    }

    [Fact]
    public void DibV5_RoundTrips_WithAlpha()
    {
        byte[] pixels = TestPixels(5, 3);
        byte[] dib = ClipboardFormats.EncodeDibV5(5, 3, pixels);
        Assert.Equal(124u, BinaryPrimitives.ReadUInt32LittleEndian(dib));
        Assert.Equal(3, BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(8)));      // bottom-up
        Assert.Equal(BI_BITFIELDS, BinaryPrimitives.ReadUInt32LittleEndian(dib.AsSpan(16)));
        Assert.Equal(0xFF000000u, BinaryPrimitives.ReadUInt32LittleEndian(dib.AsSpan(52)));
        Assert.Equal(124 + 5 * 3 * 4, dib.Length);

        // The first row of the file is the bottom row of the image.
        Assert.Equal(pixels.AsSpan(2 * 5 * 4, 5 * 4).ToArray(), dib.AsSpan(124, 5 * 4).ToArray());

        Assert.True(ClipboardFormats.TryDecodeDib(dib, out int w, out int h, out byte[] decoded));
        Assert.Equal((5, 3), (w, h));
        Assert.Equal(pixels, decoded);
    }

    [Fact]
    public void Dib_Is24BitOverWhite()
    {
        byte[] pixels = TestPixels(5, 3);
        byte[] dib = ClipboardFormats.EncodeDib(5, 3, pixels);
        Assert.Equal(40u, BinaryPrimitives.ReadUInt32LittleEndian(dib));
        Assert.Equal(24, BinaryPrimitives.ReadUInt16LittleEndian(dib.AsSpan(14)));
        int stride = (5 * 3 + 3) & ~3;
        Assert.Equal(40 + stride * 3, dib.Length);

        Assert.True(ClipboardFormats.TryDecodeDib(dib, out int w, out int h, out byte[] decoded));
        Assert.Equal((5, 3), (w, h));

        // Transparent pixels are white, opaque ones keep their color, all are opaque.
        Assert.Equal([255, 255, 255, 255], decoded.AsSpan(0, 4).ToArray());
        Assert.Equal(pixels.AsSpan(4 * 4, 3).ToArray(), decoded.AsSpan(4 * 4, 3).ToArray());
        Assert.All(Enumerable.Range(0, 15), i => Assert.Equal(255, decoded[i * 4 + 3]));
    }

    [Fact]
    public void Dib_32BitRgbWithoutAlpha_IsOpaque_AndTopDownIsRead()
    {
        // BITMAPINFOHEADER, 32bpp BI_RGB, top-down (negative height), the fourth byte unused (0).
        byte[] dib = new byte[40 + 2 * 2 * 4];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), -2);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 32);
        dib[40] = 1;  // top-left blue
        dib[40 + 8 + 2] = 9; // bottom-left red

        Assert.True(ClipboardFormats.TryDecodeDib(dib, out _, out _, out byte[] bgra));
        Assert.Equal([1, 0, 0, 255], bgra.AsSpan(0, 4).ToArray());
        Assert.Equal([0, 0, 9, 255], bgra.AsSpan(8, 4).ToArray());
    }

    [Fact]
    public void Dib_BitfieldsAfterAnInfoHeader_AreRead()
    {
        // BI_BITFIELDS with a BITMAPINFOHEADER: three DWORD masks follow the header (RGB 5-6-5 is not supported,
        // but 32-bit masks in another order are).
        byte[] dib = new byte[40 + 12 + 4];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(16), BI_BITFIELDS);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(40), 0x000000FF); // red mask (RGBA order)
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(44), 0x0000FF00);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(48), 0x00FF0000);
        BinaryPrimitives.WriteUInt32LittleEndian(dib.AsSpan(52), 0x00332211);

        Assert.True(ClipboardFormats.TryDecodeDib(dib, out _, out _, out byte[] bgra));
        Assert.Equal([0x33, 0x22, 0x11, 255], bgra);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    public void Dib_UnsupportedDepths_AreRejected(ushort bitCount)
    {
        byte[] dib = new byte[40 + 64];
        BinaryPrimitives.WriteUInt32LittleEndian(dib, 40);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(dib.AsSpan(14), bitCount);
        Assert.False(ClipboardFormats.TryDecodeDib(dib, out _, out _, out _));
        Assert.False(ClipboardFormats.TryDecodeDib(new byte[12], out _, out _, out _));
    }

    [Fact]
    public void Png_RoundTripsThroughTheDibFormats()
    {
        byte[] pixels = TestPixels(4, 4);
        byte[] png = ClipboardFormats.EncodePng(4, 4, pixels);
        Assert.True(ClipboardFormats.TryDecodeImage(png, out int w, out int h, out byte[] decoded));
        Assert.Equal((4, 4), (w, h));
        Assert.Equal(pixels, decoded);

        byte[]? fromDib = ClipboardFormats.DibToPng(ClipboardFormats.EncodeDibV5(4, 4, pixels));
        Assert.NotNull(fromDib);
        Assert.True(ClipboardFormats.TryDecodeImage(fromDib!, out _, out _, out byte[] again));
        Assert.Equal(pixels, again);
        Assert.False(ClipboardFormats.TryDecodeImage([1, 2, 3], out _, out _, out _));
    }

    [Fact]
    public void GetFormats_OffersEveryFormat_BestFirst()
    {
        byte[] png = ClipboardFormats.EncodePng(2, 2, TestPixels(2, 2));
        PlatformDataContent content = new() { Text = "t", Files = ["/a"], Png = png, Html = "<p>", Rtf = "{\\rtf1}" };
        List<(ushort Format, Func<byte[]> Encode)> formats = ClipboardFormats.GetFormats(content, s_ids);
        Assert.Equal([CF_UNICODETEXT, CF_HDROP, s_ids.Png, CF_DIBV5, CF_DIB, s_ids.Html, s_ids.Rtf], formats.Select(f => f.Format));
        Assert.Same(png, formats[2].Encode());
        Assert.True(ClipboardFormats.TryDecodeDib(formats[3].Encode(), out int w, out _, out _));
        Assert.Equal(2, w);

        // Without registered formats there is no PNG, HTML or RTF.
        Assert.Equal([CF_UNICODETEXT, CF_HDROP, CF_DIBV5, CF_DIB], ClipboardFormats.GetFormats(content, default).Select(f => f.Format));
        Assert.Empty(ClipboardFormats.GetFormats(new PlatformDataContent(), s_ids));
    }

    [Fact]
    public void Read_DecodesWhatGetFormatsEncodes()
    {
        byte[] png = ClipboardFormats.EncodePng(2, 2, TestPixels(2, 2));
        PlatformDataContent content = new() { Text = "text", Files = [@"C:\x.txt"], Png = png, Html = "<i>h</i>", Rtf = "{\\rtf1 r}" };
        FakeSource source = new(ClipboardFormats.GetFormats(content, s_ids).ToDictionary(f => f.Format, f => f.Encode()));

        PlatformDataContent read = ClipboardFormats.Read(source, s_ids);
        Assert.Equal("text", read.Text);
        Assert.Equal([@"C:\x.txt"], read.Files!);
        Assert.Equal("<i>h</i>", read.Html);
        Assert.Equal("{\\rtf1 r}", read.Rtf);
        Assert.Same(png, read.Png);
        Assert.Null(ClipboardFormats.Read(source, s_ids, includeImage: false).Png);
    }

    [Fact]
    public void ReadImage_FallsBackToTheDibFormats()
    {
        byte[] pixels = TestPixels(3, 2);
        FakeSource dibOnly = new(new() { [CF_DIB] = ClipboardFormats.EncodeDib(3, 2, pixels) });
        byte[]? png = ClipboardFormats.ReadImage(dibOnly, s_ids);
        Assert.NotNull(png);
        Assert.True(ClipboardFormats.TryDecodeImage(png!, out int w, out int h, out _));
        Assert.Equal((3, 2), (w, h));
        Assert.Null(ClipboardFormats.ReadImage(new FakeSource([]), s_ids));
    }

    private sealed class FakeSource(Dictionary<ushort, byte[]> formats) : IClipboardFormatSource
    {
        public byte[]? Get(ushort format) => formats.TryGetValue(format, out byte[]? bytes) ? bytes : null;
    }
}

/// <summary>The sizes of the Win32 structures, against the Windows SDK values for the bitness of the process.</summary>
public unsafe class StructLayoutTests
{
    public static TheoryData<string, int, int, int> Sizes => new()
    {
        // name, x86, x64, actual
        { nameof(MSG), 28, 48, sizeof(MSG) },
        { nameof(WNDCLASSEXW), 48, 80, sizeof(WNDCLASSEXW) },
        { nameof(PAINTSTRUCT), 64, 72, sizeof(PAINTSTRUCT) },
        { nameof(TRACKMOUSEEVENT), 16, 24, sizeof(TRACKMOUSEEVENT) },
        { nameof(MINMAXINFO), 40, 40, sizeof(MINMAXINFO) },
        { nameof(WINDOWPOS), 28, 40, sizeof(WINDOWPOS) },
        { nameof(BITMAPINFOHEADER), 40, 40, sizeof(BITMAPINFOHEADER) },
        { nameof(BLENDFUNCTION), 4, 4, sizeof(BLENDFUNCTION) },
        { nameof(OPENFILENAMEW), 88, 152, sizeof(OPENFILENAMEW) },
        { nameof(UPDATELAYEREDWINDOWINFO), 40, 80, sizeof(UPDATELAYEREDWINDOWINFO) },
        { nameof(ICONINFO), 20, 32, sizeof(ICONINFO) },
        { nameof(MONITORINFOEXW), 104, 104, sizeof(MONITORINFOEXW) },
        { nameof(COMPOSITIONFORM), 28, 28, sizeof(COMPOSITIONFORM) },
        { nameof(CANDIDATEFORM), 32, 32, sizeof(CANDIDATEFORM) },
        { nameof(NOTIFYICONDATAW), 956, 976, sizeof(NOTIFYICONDATAW) },
        { nameof(SHELLEXECUTEINFOW), 60, 112, sizeof(SHELLEXECUTEINFOW) },
        { nameof(FORMATETC), 20, 32, sizeof(FORMATETC) },
        { nameof(STGMEDIUM), 12, 24, sizeof(STGMEDIUM) },
        { nameof(RGNDATAHEADER), 32, 32, sizeof(RGNDATAHEADER) },
        { nameof(POINTL), 8, 8, sizeof(POINTL) },
    };

    [Theory]
    [MemberData(nameof(Sizes))]
    public void Size_MatchesTheWindowsSdk(string name, int x86, int x64, int actual)
        => Assert.True(actual == (IntPtr.Size == 8 ? x64 : x86), $"{name}: {actual}");

    [Fact]
    public void Offsets_OfTheTrickyFields()
    {
        if (IntPtr.Size != 8)
        {
            return;
        }

        NOTIFYICONDATAW n = default;
        Assert.Equal(24, (int)((byte*)&n.uCallbackMessage - (byte*)&n));
        Assert.Equal(32, (int)((byte*)&n.hIcon - (byte*)&n));
        Assert.Equal(40, (int)((byte*)n.szTip - (byte*)&n));
        Assert.Equal(304, (int)((byte*)n.szInfo - (byte*)&n));
        Assert.Equal(952, (int)((byte*)&n.guidItem - (byte*)&n));
        Assert.Equal(968, (int)((byte*)&n.hBalloonIcon - (byte*)&n));

        MSG m = default;
        Assert.Equal(16, (int)((byte*)&m.wParam - (byte*)&m));
        Assert.Equal(36, (int)((byte*)&m.pt - (byte*)&m));

        STGMEDIUM s = default;
        Assert.Equal(8, (int)((byte*)&s.unionmember - (byte*)&s));
        FORMATETC f = default;
        Assert.Equal(8, (int)((byte*)&f.ptd - (byte*)&f));
        Assert.Equal(16, (int)((byte*)&f.dwAspect - (byte*)&f));

        UPDATELAYEREDWINDOWINFO u = default;
        Assert.Equal(48, (int)((byte*)&u.crKey - (byte*)&u));
        Assert.Equal(64, (int)((byte*)&u.dwFlags - (byte*)&u));
        Assert.Equal(72, (int)((byte*)&u.prcDirty - (byte*)&u));
        Assert.Equal(16, Unsafe.SizeOf<RECT>());
    }
}
