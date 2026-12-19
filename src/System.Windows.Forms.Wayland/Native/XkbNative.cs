// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Wayland.Native;

/// <summary>
///  The libxkbcommon calls of the keyboard: the keymap the compositor sends, the state its modifier events update, the
///  keysyms and text of a key, and the compose tables of the locale (dead keys). Loaded at run time like
///  libwayland-client.
/// </summary>
internal static unsafe partial class Xkb
{
    internal const string Library = "libxkbcommon.so.0";

    internal const int KeymapFormatTextV1 = 1;
    internal const int StateModsDepressed = 1 << 0;
    internal const int StateModsLatched = 1 << 1;
    internal const int StateModsLocked = 1 << 2;
    internal const int StateModsEffective = 1 << 3;

    internal const int ComposeNothing = 0;
    internal const int ComposeComposing = 1;
    internal const int ComposeComposed = 2;
    internal const int ComposeCancelled = 3;

    internal const int ComposeFeedIgnored = 0;

    [LibraryImport(Library)]
    internal static partial IntPtr xkb_context_new(int flags);

    [LibraryImport(Library)]
    internal static partial void xkb_context_unref(IntPtr context);

    [LibraryImport(Library)]
    internal static partial IntPtr xkb_keymap_new_from_string(IntPtr context, byte* text, int format, int flags);

    [LibraryImport(Library)]
    internal static partial IntPtr xkb_keymap_new_from_names(IntPtr context, IntPtr names, int flags);

    [LibraryImport(Library)]
    internal static partial byte* xkb_keymap_get_as_string(IntPtr keymap, int format);

    [LibraryImport(Library)]
    internal static partial void xkb_keymap_unref(IntPtr keymap);

    [LibraryImport(Library)]
    internal static partial int xkb_keymap_key_repeats(IntPtr keymap, uint key);

    [LibraryImport(Library)]
    internal static partial int xkb_keymap_key_get_syms_by_level(IntPtr keymap, uint key, uint layout, uint level, uint** syms);

    [LibraryImport(Library)]
    internal static partial IntPtr xkb_state_new(IntPtr keymap);

    [LibraryImport(Library)]
    internal static partial void xkb_state_unref(IntPtr state);

    [LibraryImport(Library)]
    internal static partial int xkb_state_update_mask(IntPtr state, uint depressed, uint latched, uint locked, uint depressedLayout, uint latchedLayout, uint lockedLayout);

    [LibraryImport(Library)]
    internal static partial uint xkb_state_key_get_one_sym(IntPtr state, uint key);

    [LibraryImport(Library)]
    internal static partial uint xkb_state_key_get_layout(IntPtr state, uint key);

    [LibraryImport(Library)]
    internal static partial int xkb_state_key_get_utf8(IntPtr state, uint key, byte* buffer, nuint size);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int xkb_state_mod_name_is_active(IntPtr state, string name, int type);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int xkb_state_led_name_is_active(IntPtr state, string name);

    [LibraryImport(Library)]
    internal static partial int xkb_keysym_to_utf8(uint keysym, byte* buffer, nuint size);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr xkb_compose_table_new_from_locale(IntPtr context, string locale, int flags);

    [LibraryImport(Library)]
    internal static partial void xkb_compose_table_unref(IntPtr table);

    [LibraryImport(Library)]
    internal static partial IntPtr xkb_compose_state_new(IntPtr table, int flags);

    [LibraryImport(Library)]
    internal static partial void xkb_compose_state_unref(IntPtr state);

    [LibraryImport(Library)]
    internal static partial int xkb_compose_state_feed(IntPtr state, uint keysym);

    [LibraryImport(Library)]
    internal static partial void xkb_compose_state_reset(IntPtr state);

    [LibraryImport(Library)]
    internal static partial int xkb_compose_state_get_status(IntPtr state);

    [LibraryImport(Library)]
    internal static partial int xkb_compose_state_get_utf8(IntPtr state, byte* buffer, nuint size);
}

/// <summary>The libwayland-cursor calls of the fallback cursors (themes without the cursor-shape protocol).</summary>
internal static unsafe partial class WaylandCursorLibrary
{
    internal const string Library = "libwayland-cursor.so.0";

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr wl_cursor_theme_load(string? name, int size, IntPtr shm);

    [LibraryImport(Library)]
    internal static partial void wl_cursor_theme_destroy(IntPtr theme);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial WlCursor* wl_cursor_theme_get_cursor(IntPtr theme, string name);

    [LibraryImport(Library)]
    internal static partial IntPtr wl_cursor_image_get_buffer(WlCursorImage* image);
}

/// <summary><c>struct wl_cursor</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WlCursor
{
    internal uint ImageCount;
    internal WlCursorImage** Images;
    internal byte* Name;
}

/// <summary><c>struct wl_cursor_image</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WlCursorImage
{
    internal uint Width;
    internal uint Height;
    internal uint HotspotX;
    internal uint HotspotY;
    internal uint Delay;
}
