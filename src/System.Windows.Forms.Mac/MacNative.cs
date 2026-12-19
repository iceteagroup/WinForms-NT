// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Cocoa;

namespace System.Windows.Forms.Platform.Mac;

/// <summary>The C functions of AppKit, CoreGraphics and CoreFoundation the backend calls.</summary>
internal static unsafe class MacNative
{
    public const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    public const string QuartzCore = "/System/Library/Frameworks/QuartzCore.framework/QuartzCore";
    private const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>B, G, R, X bytes in memory (the alpha byte ignored): <c>kCGImageAlphaNoneSkipFirst | kCGBitmapByteOrder32Little</c>.</summary>
    public const uint BitmapBgrx = 6 | (2 << 12);

    /// <summary>B, G, R, A bytes in memory, premultiplied: <c>kCGImageAlphaPremultipliedFirst | kCGBitmapByteOrder32Little</c>.</summary>
    public const uint BitmapBgraPremultiplied = 2 | (2 << 12);

    [DllImport(AppKit)]
    public static extern void NSBeep();

    [DllImport(CoreFoundationLib)]
    public static extern nint CFDataCreate(nint allocator, void* bytes, nint length);

    [DllImport(CoreFoundationLib)]
    public static extern void CFRelease(nint cf);

    [DllImport(CoreFoundationLib)]
    public static extern nint CFRetain(nint cf);

    [DllImport(CoreGraphicsLib)]
    public static extern nint CGDataProviderCreateWithCFData(nint data);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGDataProviderRelease(nint provider);

    [DllImport(CoreGraphicsLib)]
    public static extern nint CGImageCreate(
        nuint width,
        nuint height,
        nuint bitsPerComponent,
        nuint bitsPerPixel,
        nuint bytesPerRow,
        nint space,
        uint bitmapInfo,
        nint provider,
        nint decode,
        byte shouldInterpolate,
        int intent);

    [DllImport(CoreGraphicsLib)]
    public static extern void CGImageRelease(nint image);

    [DllImport(CoreGraphicsLib)]
    public static extern nint CGColorSpaceCreateWithName(nint name);

    [DllImport(CoreGraphicsLib)]
    public static extern nint CGColorSpaceCreateDeviceRGB();

    private static nint s_srgb;

    /// <summary>The sRGB color space (the color space of WinForms colors), created once.</summary>
    public static nint SrgbColorSpace
    {
        get
        {
            if (s_srgb == 0)
            {
                nint library = NativeLibrary.Load(CoreGraphicsLib);
                nint name = NativeLibrary.TryGetExport(library, "kCGColorSpaceSRGB", out nint address) ? *(nint*)address : 0;
                s_srgb = name != 0 ? CGColorSpaceCreateWithName(name) : 0;
                if (s_srgb == 0)
                {
                    s_srgb = CGColorSpaceCreateDeviceRGB();
                }
            }

            return s_srgb;
        }
    }

    /// <summary>
    ///  A CGImage (+1) with a copy of 32-bit pixels laid out as B, G, R, A bytes: opaque (alpha ignored) or premultiplied.
    /// </summary>
    public static nint CreateImage(void* pixels, int width, int height, int stride, bool premultipliedAlpha)
    {
        nint data = CFDataCreate(0, pixels, (nint)stride * height);
        nint provider = CGDataProviderCreateWithCFData(data);
        CFRelease(data);
        nint image = CGImageCreate(
            (nuint)width,
            (nuint)height,
            8,
            32,
            (nuint)stride,
            SrgbColorSpace,
            premultipliedAlpha ? BitmapBgraPremultiplied : BitmapBgrx,
            provider,
            0,
            0,
            0);
        CGDataProviderRelease(provider);
        return image;
    }

    /// <summary>
    ///  A CGImage (+1) of a bitmap (any format): its pixels converted to premultiplied B, G, R, A.
    /// </summary>
    public static nint CreateImage(System.Drawing.Bitmap bitmap)
    {
        using System.Drawing.Bitmap copy = new(bitmap.Width, bitmap.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (System.Drawing.Graphics g = System.Drawing.Graphics.FromImage(copy))
        {
            g.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
        }

        System.Drawing.Imaging.BitmapData data = copy.LockBits(
            new System.Drawing.Rectangle(0, 0, copy.Width, copy.Height),
            System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            int stride = copy.Width * 4;
            byte[] pixels = new byte[stride * copy.Height];
            fixed (byte* target = pixels)
            {
                for (int y = 0; y < copy.Height; y++)
                {
                    MacPixels.CopyRow((uint*)((byte*)data.Scan0 + ((long)y * data.Stride)), (uint*)(target + (y * stride)), copy.Width, premultiply: true);
                }

                return CreateImage(target, copy.Width, copy.Height, stride, premultipliedAlpha: true);
            }
        }
        finally
        {
            copy.UnlockBits(data);
        }
    }

    /// <summary>An autoreleased <c>NSImage</c> of a bitmap, <paramref name="size"/> points large.</summary>
    public static nint CreateNSImage(System.Drawing.Bitmap bitmap, CGSize size)
    {
        nint image = CreateImage(bitmap);
        try
        {
            nint nsImage = ObjC.SendObjectSize(ObjC.Send(ObjC.Class("NSImage"), "alloc"), "initWithCGImage:size:", image, size);
            return ObjC.Send(nsImage, "autorelease");
        }
        finally
        {
            CGImageRelease(image);
        }
    }
}

/// <summary>Pixel conversion between WinForms surfaces and CoreGraphics images.</summary>
internal static unsafe class MacPixels
{
    /// <summary>
    ///  Copies a row of Format32bppArgb pixels (B, G, R, A bytes, straight alpha). The layout is the one of the
    ///  CoreGraphics images of the backend, so opaque rows are copied as they are; <paramref name="premultiply"/>
    ///  premultiplies the color by the alpha for the images of transparent windows.
    /// </summary>
    public static void CopyRow(ReadOnlySpan<uint> source, Span<uint> target, bool premultiply)
    {
        fixed (uint* s = source)
        fixed (uint* t = target)
        {
            CopyRow(s, t, Math.Min(source.Length, target.Length), premultiply);
        }
    }

    /// <inheritdoc cref="CopyRow(ReadOnlySpan{uint}, Span{uint}, bool)"/>
    public static void CopyRow(uint* source, uint* target, int count, bool premultiply)
    {
        if (!premultiply)
        {
            Buffer.MemoryCopy(source, target, count * 4L, count * 4L);
            return;
        }

        for (int i = 0; i < count; i++)
        {
            uint p = source[i];
            uint a = p >> 24;
            if (a == 255)
            {
                target[i] = p;
            }
            else if (a == 0)
            {
                target[i] = 0;
            }
            else
            {
                uint r = ((((p >> 16) & 0xFF) * a) + 127) / 255;
                uint g = ((((p >> 8) & 0xFF) * a) + 127) / 255;
                uint b = (((p & 0xFF) * a) + 127) / 255;
                target[i] = (a << 24) | (r << 16) | (g << 8) | b;
            }
        }
    }
}
