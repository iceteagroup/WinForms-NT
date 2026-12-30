// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

/// <summary>
///  The window a <c>WebKitWebView</c> renders into: GTK's <c>GtkOffscreenWindow</c> under another type. WebKit looks for
///  that type and takes its page for one in no window, where audio and video never load. This one has the same class
///  functions and is a plain <c>GtkWindow</c> to WebKit.
/// </summary>
internal static unsafe class WebKitGtkFrameWindow
{
    private const int LogLevelCritical = 1 << 3;

    private static nuint s_type;
    private static nuint s_classSize;

    /// <summary>Creates the window with <paramref name="view"/> in it.</summary>
    internal static nint Create(nint view)
    {
        if (s_type == 0)
        {
            GObject.TypeQuery query;
            GObject.QueryType(Gtk.OffscreenWindowGetType(), &query);
            s_classSize = query.ClassSize;
            s_type = GObject.RegisterType(Gtk.WindowGetType(), "WinFormsNtFrameWindow", query.ClassSize, (nint)(delegate* unmanaged<nint, nint, void>)&InitClass, query.InstanceSize, 0, 0);
        }

        nint window = GObject.NewWithProperties(s_type, 0, 0, 0);
        Gtk.ContainerAdd(window, view);
        return window;
    }

    /// <summary>Shows the window and the view.</summary>
    internal static void Show(nint window)
    {
        // WebKit asks which monitor the window is on, and an offscreen one is on none: GDK would write that to the error output.
        uint quiet = GLib.LogSetHandler("Gdk", LogLevelCritical, (nint)(delegate* unmanaged<nint, int, nint, nint, void>)&Ignore, 0);
        Gtk.WidgetShowAll(window);
        GLib.LogRemoveHandler("Gdk", quiet);
    }

    /// <summary>The cairo surface with the window's pixels (not referenced), or 0.</summary>
    internal static nint GetSurface(nint window)
        => Gtk.WidgetGetWindow(window) is not 0 and var drawn ? Gtk.GdkOffscreenWindowGetSurface(drawn) : 0;

    // The class starts as a copy of GtkWindow's; its own type is the first field.
    [UnmanagedCallersOnly]
    private static void InitClass(nint type, nint data)
    {
        nint offscreen = GObject.ClassRef(Gtk.OffscreenWindowGetType());
        NativeMemory.Copy((void*)(offscreen + sizeof(nuint)), (void*)(type + sizeof(nuint)), s_classSize - (nuint)sizeof(nuint));
    }

    [UnmanagedCallersOnly]
    private static void Ignore(nint domain, int level, nint message, nint data)
    {
    }
}
