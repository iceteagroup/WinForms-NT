// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Wayland.Native;

namespace System.Windows.Forms.Platform.Wayland;

/// <summary>
///  The pointer's cursor over the windows of the application: the compositor's own cursors through
///  <c>wp_cursor_shape_v1</c> when it has the protocol, else the cursor theme (XCURSOR_THEME, XCURSOR_SIZE) loaded with
///  libwayland-cursor on a cursor surface (its default theme has the basic shapes when no theme is installed), and
///  custom cursors (bitmaps) on that surface from a wl_shm buffer. Hidden is a null cursor surface.
/// </summary>
internal sealed unsafe class WaylandCursors : IDisposable
{
    private readonly WaylandPlatform _platform;
    private readonly WaylandSeat _seat;
    private readonly Dictionary<int, IntPtr> _themes = [];
    private WlProxy? _surface;
    private WaylandBuffer? _customBuffer;
    private bool _themeLibraryMissing;

    internal WaylandCursors(WaylandPlatform platform, WaylandSeat seat)
    {
        _platform = platform;
        _seat = seat;
    }

    /// <summary>The cursor-shape-v1 shape of a cursor (pure).</summary>
    internal static uint Shape(PlatformCursorShape shape) => shape switch
    {
        PlatformCursorShape.IBeam => 9, // text
        PlatformCursorShape.Wait => 6, // wait
        PlatformCursorShape.AppStarting => 5, // progress
        PlatformCursorShape.Cross => 8, // crosshair
        PlatformCursorShape.Hand => 4, // pointer
        PlatformCursorShape.Help => 3, // help
        PlatformCursorShape.No => 15, // not_allowed
        PlatformCursorShape.SizeAll => 13, // move
        PlatformCursorShape.SizeNESW => 28, // nesw_resize
        PlatformCursorShape.SizeNS => 27, // ns_resize
        PlatformCursorShape.SizeNWSE => 29, // nwse_resize
        PlatformCursorShape.SizeWE => 26, // ew_resize
        PlatformCursorShape.UpArrow => 1, // default (no up arrow in the protocol)
        PlatformCursorShape.HSplit => 31, // row_resize
        PlatformCursorShape.VSplit => 30, // col_resize
        _ => 1, // default
    };

    /// <summary>The names of a cursor in cursor themes, CSS names first (pure).</summary>
    internal static string[] ThemeNames(PlatformCursorShape shape) => shape switch
    {
        PlatformCursorShape.IBeam => ["text", "xterm"],
        PlatformCursorShape.Wait => ["wait", "watch"],
        PlatformCursorShape.AppStarting => ["progress", "left_ptr_watch", "watch"],
        PlatformCursorShape.Cross => ["crosshair", "cross"],
        PlatformCursorShape.Hand => ["pointer", "hand2", "hand1"],
        PlatformCursorShape.Help => ["help", "question_arrow"],
        PlatformCursorShape.No => ["not-allowed", "crossed_circle"],
        PlatformCursorShape.SizeAll => ["move", "fleur"],
        PlatformCursorShape.SizeNESW => ["nesw-resize", "fd_double_arrow", "bottom_left_corner"],
        PlatformCursorShape.SizeNS => ["ns-resize", "sb_v_double_arrow", "v_double_arrow"],
        PlatformCursorShape.SizeNWSE => ["nwse-resize", "bd_double_arrow", "bottom_right_corner"],
        PlatformCursorShape.SizeWE => ["ew-resize", "sb_h_double_arrow", "h_double_arrow"],
        PlatformCursorShape.UpArrow => ["up-arrow", "sb_up_arrow", "center_ptr"],
        PlatformCursorShape.HSplit => ["row-resize", "sb_v_double_arrow"],
        PlatformCursorShape.VSplit => ["col-resize", "sb_h_double_arrow"],
        _ => ["default", "left_ptr"],
    };

    /// <summary>Shows the cursor of <paramref name="window"/> (when the pointer is over it).</summary>
    internal void Apply(WaylandWindow window)
    {
        if (_seat.Pointer is not { } pointer || _seat.PointerWindow != window)
        {
            return;
        }

        PlatformCursorShape shape = window.CursorShape;
        uint serial = _seat.PointerEnterSerial;
        if (shape == PlatformCursorShape.Hidden)
        {
            pointer.Send(0 /* set_cursor */, [Wl.UInt(serial), Wl.Object(null), Wl.Int(0), Wl.Int(0)]);
            return;
        }

        if (shape == PlatformCursorShape.Custom && window.CustomCursor is { } custom)
        {
            SetCustom(pointer, serial, custom, window.CustomHotSpot);
            return;
        }

        if (_seat.CursorShapeDevice is { } device)
        {
            device.Send(1 /* set_shape */, [Wl.UInt(serial), Wl.UInt(Shape(shape))]);
            return;
        }

        SetThemed(pointer, serial, shape, window.Scale);
    }

    private WlProxy CursorSurface() => _surface ??= _platform.Compositor!.Create(0 /* create_surface */, WlProtocols.Core.Surface, [Wl.NewId]);

    private void SetThemed(WlProxy pointer, uint serial, PlatformCursorShape shape, float windowScale)
    {
        int scale = Math.Max(1, (int)MathF.Ceiling(windowScale));
        IntPtr theme = Theme(scale);
        if (theme == IntPtr.Zero)
        {
            return;
        }

        WlCursor* cursor = null;
        foreach (string name in ThemeNames(shape))
        {
            cursor = WaylandCursorLibrary.wl_cursor_theme_get_cursor(theme, name);
            if (cursor is not null)
            {
                break;
            }
        }

        if (cursor is null || cursor->ImageCount == 0)
        {
            cursor = WaylandCursorLibrary.wl_cursor_theme_get_cursor(theme, "left_ptr");
            if (cursor is null || cursor->ImageCount == 0)
            {
                return;
            }
        }

        WlCursorImage* image = cursor->Images[0];
        IntPtr buffer = WaylandCursorLibrary.wl_cursor_image_get_buffer(image);
        if (buffer == IntPtr.Zero)
        {
            return;
        }

        WlProxy surface = CursorSurface();
        surface.Send(1 /* attach */, [new WlArgument { P = buffer }, Wl.Int(0), Wl.Int(0)]);
        if (surface.Version >= 3)
        {
            surface.Send(8 /* set_buffer_scale */, [Wl.Int(scale)]);
        }

        surface.Send(2 /* damage */, [Wl.Int(0), Wl.Int(0), Wl.Int(int.MaxValue / 4), Wl.Int(int.MaxValue / 4)]);
        surface.Send(6 /* commit */);
        pointer.Send(0 /* set_cursor */, [Wl.UInt(serial), Wl.Object(surface), Wl.Int((int)image->HotspotX / scale), Wl.Int((int)image->HotspotY / scale)]);
    }

    private IntPtr Theme(int scale)
    {
        if (_themeLibraryMissing || _platform.Shm is not { } shm)
        {
            return IntPtr.Zero;
        }

        if (_themes.TryGetValue(scale, out IntPtr theme))
        {
            return theme;
        }

        int size = int.TryParse(Environment.GetEnvironmentVariable("XCURSOR_SIZE"), out int requested) && requested > 0 ? requested : 24;
        try
        {
            theme = WaylandCursorLibrary.wl_cursor_theme_load(Environment.GetEnvironmentVariable("XCURSOR_THEME"), size * scale, shm.Handle);
        }
        catch (DllNotFoundException)
        {
            WaylandPlatform.Log("libwayland-cursor is not installed: the compositor's default cursor stays");
            _themeLibraryMissing = true;
            return IntPtr.Zero;
        }

        _themes[scale] = theme;
        return theme;
    }

    // A bitmap cursor (logical size: one pixel per surface unit) on the cursor surface.
    private void SetCustom(WlProxy pointer, uint serial, Bitmap bitmap, Point hotSpot)
    {
        int width = Math.Max(1, bitmap.Width);
        int height = Math.Max(1, bitmap.Height);
        _customBuffer?.Dispose();
        _customBuffer = WaylandBuffer.Create(_platform.Shm!, width, height, WaylandBuffer.FormatArgb8888);
        if (_customBuffer is null)
        {
            return;
        }

        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            Span<uint> pixels = _customBuffer.Pixels;
            for (int y = 0; y < height; y++)
            {
                uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
                for (int x = 0; x < width; x++)
                {
                    pixels[(y * width) + x] = WaylandBuffer.Premultiply(row[x], 256);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        WlProxy surface = CursorSurface();
        surface.Send(1 /* attach */, [Wl.Object(_customBuffer.Buffer), Wl.Int(0), Wl.Int(0)]);
        if (surface.Version >= 3)
        {
            surface.Send(8 /* set_buffer_scale */, [Wl.Int(1)]);
        }

        surface.Send(2 /* damage */, [Wl.Int(0), Wl.Int(0), Wl.Int(width), Wl.Int(height)]);
        surface.Send(6 /* commit */);
        pointer.Send(0 /* set_cursor */, [Wl.UInt(serial), Wl.Object(surface), Wl.Int(Math.Clamp(hotSpot.X, 0, width - 1)), Wl.Int(Math.Clamp(hotSpot.Y, 0, height - 1))]);
    }

    public void Dispose()
    {
        _surface?.Destroy(0);
        _surface = null;
        _customBuffer?.Dispose();
        _customBuffer = null;
        foreach (IntPtr theme in _themes.Values)
        {
            if (theme != IntPtr.Zero)
            {
                WaylandCursorLibrary.wl_cursor_theme_destroy(theme);
            }
        }

        _themes.Clear();
    }
}
