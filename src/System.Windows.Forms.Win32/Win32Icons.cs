// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Windows.Forms.Platform.Win32.Interop;
using static System.Windows.Forms.Platform.Win32.Interop.Win32Const;

namespace System.Windows.Forms.Platform.Win32;

/// <summary>HICON/HCURSOR from 32bpp ARGB bitmaps, and the cache of the cursors.</summary>
internal static unsafe class Win32Icons
{
    private static readonly Dictionary<PlatformCursorShape, nint> s_system = [];
    private static readonly Dictionary<(Bitmap Bitmap, Point HotSpot), nint> s_custom = new(new CustomCursorComparer());

    /// <summary>
    ///  Creates an icon (<paramref name="cursor"/> false) or a cursor from a bitmap, at <paramref name="size"/> when given.
    ///  The color bitmap is a 32bpp top-down DIB section of straight (not premultiplied) BGRA, the format of 32-bit
    ///  icons; the mask is a monochrome bitmap of zeros (ignored when the color bitmap has alpha). CreateIconIndirect
    ///  copies both bitmaps, which are deleted here. Returns 0 on failure; the caller destroys the result.
    /// </summary>
    public static nint Create(Bitmap bitmap, bool cursor, Point hotSpot = default, Size? size = null)
    {
        Bitmap source = bitmap;
        if (size is { } s && s != bitmap.Size && s.Width > 0 && s.Height > 0)
        {
            source = new Bitmap(bitmap, s);
        }

        try
        {
            int width = source.Width;
            int height = source.Height;
            byte[] pixels = ClipboardFormats.ReadPixels(source);
            BITMAPINFOHEADER header = new()
            {
                biSize = (uint)sizeof(BITMAPINFOHEADER),
                biWidth = width,
                biHeight = -height,
                biPlanes = 1,
                biBitCount = 32,
                biCompression = BI_RGB,
            };

            void* bits;
            nint color = Gdi32.CreateDIBSection(0, &header, DIB_RGB_COLORS, &bits, 0, 0);
            if (color == 0)
            {
                return 0;
            }

            pixels.CopyTo(new Span<byte>(bits, pixels.Length));
            int maskStride = ((width + 15) / 16) * 2;
            byte[] maskBits = new byte[maskStride * height];
            nint mask;
            fixed (byte* m = maskBits)
            {
                mask = Gdi32.CreateBitmap(width, height, 1, 1, m);
            }

            ICONINFO info = new()
            {
                fIcon = cursor ? 0 : 1,
                xHotspot = (uint)Math.Max(0, hotSpot.X),
                yHotspot = (uint)Math.Max(0, hotSpot.Y),
                hbmMask = mask,
                hbmColor = color,
            };

            nint icon = User32.CreateIconIndirect(&info);
            Gdi32.DeleteObject(color);
            Gdi32.DeleteObject(mask);
            return icon;
        }
        finally
        {
            if (!ReferenceEquals(source, bitmap))
            {
                source.Dispose();
            }
        }
    }

    /// <summary>The cursor of a shape (shared, never destroyed for system cursors), 0 for a hidden cursor.</summary>
    public static nint GetCursor(PlatformCursorShape shape, Bitmap? custom, Point hotSpot)
    {
        if (shape == PlatformCursorShape.Custom && custom is not null)
        {
            if (!s_custom.TryGetValue((custom, hotSpot), out nint cached))
            {
                cached = Create(custom, cursor: true, hotSpot);
                s_custom[(custom, hotSpot)] = cached;
            }

            return cached != 0 ? cached : GetCursor(PlatformCursorShape.Default, null, default);
        }

        if (!s_system.TryGetValue(shape, out nint system))
        {
            int id = Win32Mapping.ToSystemCursor(shape);
            system = id == 0 ? 0 : User32.LoadCursor(0, id);
            s_system[shape] = system;
        }

        return system;
    }

    /// <summary>Destroys the custom cursors (system cursors are shared resources).</summary>
    public static void Dispose()
    {
        foreach (nint cursor in s_custom.Values)
        {
            if (cursor != 0)
            {
                User32.DestroyIcon(cursor);
            }
        }

        s_custom.Clear();
        s_system.Clear();
    }

    private sealed class CustomCursorComparer : IEqualityComparer<(Bitmap Bitmap, Point HotSpot)>
    {
        public bool Equals((Bitmap Bitmap, Point HotSpot) x, (Bitmap Bitmap, Point HotSpot) y)
            => ReferenceEquals(x.Bitmap, y.Bitmap) && x.HotSpot == y.HotSpot;

        public int GetHashCode((Bitmap Bitmap, Point HotSpot) obj)
            => HashCode.Combine(Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj.Bitmap), obj.HotSpot);
    }
}
