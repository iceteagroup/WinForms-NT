// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms.Platform.X11.Native;

namespace System.Windows.Forms.Platform.X11;

/// <summary>
///  The cursors of the display: the user's cursor theme through libXcursor (the CSS names current themes have, then
///  the classic X names), else the core cursor font; an empty pixmap cursor for <see cref="PlatformCursorShape.Hidden"/>;
///  custom cursors as ARGB Xcursor images, resampled to device pixels.
/// </summary>
internal static unsafe class X11Cursors
{
    // Cursor font shapes (X11/cursorfont.h).
    private const uint XC_X_cursor = 0;
    private const uint XC_bottom_left_corner = 12;
    private const uint XC_bottom_right_corner = 14;
    private const uint XC_crosshair = 34;
    private const uint XC_fleur = 52;
    private const uint XC_hand2 = 60;
    private const uint XC_left_ptr = 68;
    private const uint XC_question_arrow = 92;
    private const uint XC_sb_h_double_arrow = 108;
    private const uint XC_sb_up_arrow = 114;
    private const uint XC_sb_v_double_arrow = 116;
    private const uint XC_watch = 150;
    private const uint XC_xterm = 152;

    private static readonly Dictionary<PlatformCursorShape, IntPtr> s_system = [];
    private static readonly Dictionary<(Bitmap Image, Point HotSpot, float Scale), IntPtr> s_custom = [];

    /// <summary>The theme names to try for a cursor, best first (pure).</summary>
    internal static string[] ThemeNames(PlatformCursorShape shape) => shape switch
    {
        PlatformCursorShape.IBeam => ["text", "xterm"],
        PlatformCursorShape.Wait => ["wait", "watch"],
        PlatformCursorShape.AppStarting => ["progress", "left_ptr_watch", "half-busy", "wait", "watch"],
        PlatformCursorShape.Hand => ["pointer", "hand2", "hand1"],
        PlatformCursorShape.Help => ["help", "question_arrow", "whats_this"],
        PlatformCursorShape.Cross => ["crosshair", "cross"],
        PlatformCursorShape.UpArrow => ["up-arrow", "sb_up_arrow", "center_ptr"],
        PlatformCursorShape.SizeWE => ["ew-resize", "sb_h_double_arrow", "h_double_arrow"],
        PlatformCursorShape.VSplit => ["col-resize", "sb_h_double_arrow", "ew-resize"],
        PlatformCursorShape.SizeNS => ["ns-resize", "sb_v_double_arrow", "v_double_arrow"],
        PlatformCursorShape.HSplit => ["row-resize", "sb_v_double_arrow", "ns-resize"],
        PlatformCursorShape.SizeNWSE => ["nwse-resize", "size_fdiag", "bottom_right_corner"],
        PlatformCursorShape.SizeNESW => ["nesw-resize", "size_bdiag", "bottom_left_corner"],
        PlatformCursorShape.SizeAll => ["move", "fleur", "all-scroll"],
        PlatformCursorShape.No => ["not-allowed", "crossed_circle", "forbidden"],
        _ => ["default", "left_ptr"],
    };

    /// <summary>Gets the cursor of a shape (created once), or of a custom image at the device scale.</summary>
    internal static IntPtr Get(IntPtr display, IntPtr root, PlatformCursorShape shape, Bitmap? custom = null, Point hotSpot = default, float scale = 1f)
    {
        if (shape == PlatformCursorShape.Custom && custom is not null)
        {
            if (!s_custom.TryGetValue((custom, hotSpot, scale), out IntPtr cursor))
            {
                cursor = CreateCustom(display, custom, hotSpot, scale);
                s_custom[(custom, hotSpot, scale)] = cursor;
            }

            if (cursor != IntPtr.Zero)
            {
                return cursor;
            }

            shape = PlatformCursorShape.Default;
        }

        if (!s_system.TryGetValue(shape, out IntPtr existing))
        {
            existing = shape == PlatformCursorShape.Hidden ? CreateBlank(display, root) : Load(display, shape);
            s_system[shape] = existing;
        }

        return existing;
    }

    /// <summary>Loads a named cursor of the theme (drag and drop feedback: "dnd-copy"...), or 0.</summary>
    internal static IntPtr LoadThemed(IntPtr display, string name)
    {
        try
        {
            byte* text = stackalloc byte[64];
            int length = Encoding.ASCII.GetBytes(name, new Span<byte>(text, 63));
            text[length] = 0;
            return XCursor.XcursorLibraryLoadCursor(display, text);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return IntPtr.Zero;
        }
    }

    private static IntPtr Load(IntPtr display, PlatformCursorShape shape)
    {
        foreach (string theme in ThemeNames(shape))
        {
            IntPtr loaded = LoadThemed(display, theme);
            if (loaded != IntPtr.Zero)
            {
                return loaded;
            }
        }

        uint font = shape switch
        {
            PlatformCursorShape.IBeam => XC_xterm,
            PlatformCursorShape.Wait or PlatformCursorShape.AppStarting => XC_watch,
            PlatformCursorShape.Hand => XC_hand2,
            PlatformCursorShape.Help => XC_question_arrow,
            PlatformCursorShape.Cross => XC_crosshair,
            PlatformCursorShape.UpArrow => XC_sb_up_arrow,
            PlatformCursorShape.SizeWE or PlatformCursorShape.VSplit => XC_sb_h_double_arrow,
            PlatformCursorShape.SizeNS or PlatformCursorShape.HSplit => XC_sb_v_double_arrow,
            PlatformCursorShape.SizeNWSE => XC_bottom_right_corner,
            PlatformCursorShape.SizeNESW => XC_bottom_left_corner,
            PlatformCursorShape.SizeAll => XC_fleur,
            PlatformCursorShape.No => XC_X_cursor,
            _ => XC_left_ptr,
        };
        return Xlib.XCreateFontCursor(display, font);
    }

    private static IntPtr CreateBlank(IntPtr display, IntPtr root)
    {
        IntPtr pixmap = Xlib.XCreatePixmap(display, root, 1, 1, 1);
        IntPtr gc = Xlib.XCreateGC(display, pixmap, 0, null);
        Xlib.XSetForeground(display, gc, 0);
        Xlib.XFillRectangle(display, pixmap, gc, 0, 0, 1, 1);
        Xlib.XFreeGC(display, gc);
        XColor black = default;
        IntPtr cursor = Xlib.XCreatePixmapCursor(display, pixmap, pixmap, &black, &black, 0, 0);
        Xlib.XFreePixmap(display, pixmap);
        return cursor;
    }

    /// <summary>A cursor of an image in logical units, resampled to <paramref name="scale"/> device pixels per unit.</summary>
    private static IntPtr CreateCustom(IntPtr display, Bitmap image, Point hotSpot, float scale)
    {
        try
        {
            using Bitmap? resampled = scale == 1f ? null : Resample(image, scale);
            Bitmap source = resampled ?? image;
            XcursorImage* cursor = XCursor.XcursorImageCreate(source.Width, source.Height);
            if (cursor == null)
            {
                return IntPtr.Zero;
            }

            try
            {
                cursor->XHot = (uint)Math.Clamp((int)Math.Round(hotSpot.X * scale), 0, source.Width - 1);
                cursor->YHot = (uint)Math.Clamp((int)Math.Round(hotSpot.Y * scale), 0, source.Height - 1);
                BitmapData data = source.LockBits(new Rectangle(Point.Empty, source.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < source.Height; y++)
                    {
                        uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                        for (int x = 0; x < source.Width; x++)
                        {
                            cursor->Pixels[(y * source.Width) + x] = Premultiply(row[x]);
                        }
                    }
                }
                finally
                {
                    source.UnlockBits(data);
                }

                return XCursor.XcursorImageLoadCursor(display, cursor);
            }
            finally
            {
                XCursor.XcursorImageDestroy(cursor);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>A straight ARGB pixel premultiplied by its alpha (Xcursor images and ARGB visuals are premultiplied).</summary>
    internal static uint Premultiply(uint argb)
    {
        uint a = argb >> 24;
        if (a == 255)
        {
            return argb;
        }

        if (a == 0)
        {
            return 0;
        }

        uint r = ((argb >> 16) & 0xFF) * a / 255;
        uint g = ((argb >> 8) & 0xFF) * a / 255;
        uint b = (argb & 0xFF) * a / 255;
        return (a << 24) | (r << 16) | (g << 8) | b;
    }

    /// <summary>Resamples an image: nearest neighbor at whole scales (crisp pixel art), bicubic otherwise.</summary>
    private static Bitmap Resample(Bitmap image, float scale)
    {
        int width = Math.Max(1, (int)Math.Ceiling((image.Width * scale) - 0.001f));
        int height = Math.Max(1, (int)Math.Ceiling((image.Height * scale) - 0.001f));
        Bitmap result = new(width, height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.InterpolationMode = scale == MathF.Round(scale) ? System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor : System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        g.DrawImage(image, new Rectangle(0, 0, width, height));
        return result;
    }

    internal static void Dispose(IntPtr display)
    {
        foreach (IntPtr cursor in s_system.Values.Concat(s_custom.Values))
        {
            if (cursor != IntPtr.Zero)
            {
                Xlib.XFreeCursor(display, cursor);
            }
        }

        s_system.Clear();
        s_custom.Clear();
    }
}
