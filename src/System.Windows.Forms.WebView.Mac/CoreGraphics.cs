// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Cocoa;

/// <summary>The CoreGraphics C functions of the host: snapshot pixels and mask paths (C calling convention).</summary>
internal static unsafe class CoreGraphics
{
    private const string Lib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    /// <summary><c>kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little</c>: B, G, R, A bytes in memory.</summary>
    public const uint BitmapBgraPremultiplied = 2 | (2 << 12);

    [DllImport(Lib)]
    public static extern nuint CGImageGetWidth(nint image);

    [DllImport(Lib)]
    public static extern nuint CGImageGetHeight(nint image);

    [DllImport(Lib)]
    public static extern nint CGColorSpaceCreateDeviceRGB();

    [DllImport(Lib)]
    public static extern void CGColorSpaceRelease(nint space);

    [DllImport(Lib)]
    public static extern nint CGBitmapContextCreate(void* data, nuint width, nuint height, nuint bitsPerComponent, nuint bytesPerRow, nint space, uint bitmapInfo);

    [DllImport(Lib)]
    public static extern void CGContextDrawImage(nint context, CGRect rect, nint image);

    [DllImport(Lib)]
    public static extern void CGContextRelease(nint context);

    [DllImport(Lib)]
    public static extern nint CGPathCreateMutable();

    [DllImport(Lib)]
    public static extern void CGPathAddRect(nint path, nint transform, CGRect rect);

    [DllImport(Lib)]
    public static extern void CGPathRelease(nint path);
}
