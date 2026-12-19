// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

// The native API of the WPE host (WpeWebView), besides the WebKit GLib API shared with WebKitGTK (Native.cs):
//   libwpe-1.0                 the view backend: size, scale, activity state, input events
//   libWPEBackend-fdo-1.0      the "exportable" view backend whose frames come back as wl_shm buffers (SHM mode)
//   libwayland-server          the pixels of a wl_shm buffer
//   libWPEWebKit-2.0           webkit_web_view_backend_new / webkit_web_view_new(backend) (WPE-only signatures)
// Layouts follow wpe/input.h (libwpe 1.x) and wpe/view-backend-exportable.h (WPEBackend-fdo 1.x).

internal static unsafe partial class WpeNative
{
    private const string LibWpe = "libwpe-1.0.so.1";
    private const string LibFdo = "libWPEBackend-fdo-1.0.so.1";
    private const string LibWayland = "libwayland-server.so.0";
    private const string LibWebKit = WebKitLibraries.Wpe;

    internal const string FdoBackendLibrary = LibFdo;

    internal const uint ActivityVisible = 1 << 0;
    internal const uint ActivityFocused = 1 << 1;
    internal const uint ActivityInWindow = 1 << 2;

    internal const int PointerMotion = 1;
    internal const int PointerButton = 2;
    internal const int AxisMotionSmooth = 2;
    internal const int AxisMask2D = 1 << 16;

    internal const uint WlShmFormatArgb8888 = 0;
    internal const uint WlShmFormatXrgb8888 = 1;

    [StructLayout(LayoutKind.Sequential)]
    internal struct PointerEvent
    {
        public int Type;
        public uint Time;
        public int X;
        public int Y;
        public uint Button;
        public uint State;
        public uint Modifiers;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AxisEvent
    {
        public int Type;
        public uint Time;
        public int X;
        public int Y;
        public uint Axis;
        public int Value;
        public uint Modifiers;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Axis2DEvent
    {
        public AxisEvent Base;
        public double XAxis;
        public double YAxis;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardEvent
    {
        public uint Time;
        public uint KeyCode;
        public uint HardwareKeyCode;
        public byte Pressed;
        public uint Modifiers;
    }

    /// <summary>struct wpe_view_backend_exportable_fdo_client: the callbacks of an exportable view backend.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ExportableClient
    {
        public nint ExportBufferResource;
        public nint ExportDmabufResource;
        public nint ExportShmBuffer;
        public nint Reserved0;
        public nint Reserved1;
    }

    [LibraryImport(LibWpe, EntryPoint = "wpe_loader_init", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool LoaderInit(string implementationLibrary);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_dispatch_set_size")]
    internal static partial void ViewBackendSetSize(nint backend, uint width, uint height);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_dispatch_set_device_scale_factor")]
    internal static partial void ViewBackendSetDeviceScaleFactor(nint backend, float factor);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_add_activity_state")]
    internal static partial void ViewBackendAddActivityState(nint backend, uint state);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_remove_activity_state")]
    internal static partial void ViewBackendRemoveActivityState(nint backend, uint state);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_dispatch_pointer_event")]
    internal static partial void ViewBackendDispatchPointerEvent(nint backend, PointerEvent* e);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_dispatch_axis_event")]
    internal static partial void ViewBackendDispatchAxisEvent(nint backend, AxisEvent* e);

    [LibraryImport(LibWpe, EntryPoint = "wpe_view_backend_dispatch_keyboard_event")]
    internal static partial void ViewBackendDispatchKeyboardEvent(nint backend, KeyboardEvent* e);

    [LibraryImport(LibFdo, EntryPoint = "wpe_fdo_initialize_shm")]
    [return: MarshalAs(UnmanagedType.U1)]
    internal static partial bool FdoInitializeShm();

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_create")]
    internal static partial nint ExportableCreate(ExportableClient* client, nint data, uint width, uint height);

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_destroy")]
    internal static partial void ExportableDestroy(nint exportable);

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_get_view_backend")]
    internal static partial nint ExportableGetViewBackend(nint exportable);

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_dispatch_frame_complete")]
    internal static partial void ExportableDispatchFrameComplete(nint exportable);

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_dispatch_release_shm_exported_buffer")]
    internal static partial void ExportableReleaseShmBuffer(nint exportable, nint buffer);

    [LibraryImport(LibFdo, EntryPoint = "wpe_view_backend_exportable_fdo_dispatch_release_buffer")]
    internal static partial void ExportableReleaseBuffer(nint exportable, nint bufferResource);

    [LibraryImport(LibFdo, EntryPoint = "wpe_fdo_shm_exported_buffer_get_shm_buffer")]
    internal static partial nint ShmExportedBufferGetShmBuffer(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_get_data")]
    internal static partial nint ShmBufferGetData(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_get_stride")]
    internal static partial int ShmBufferGetStride(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_get_format")]
    internal static partial uint ShmBufferGetFormat(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_get_width")]
    internal static partial int ShmBufferGetWidth(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_get_height")]
    internal static partial int ShmBufferGetHeight(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_begin_access")]
    internal static partial void ShmBufferBeginAccess(nint buffer);

    [LibraryImport(LibWayland, EntryPoint = "wl_shm_buffer_end_access")]
    internal static partial void ShmBufferEndAccess(nint buffer);

    [LibraryImport(LibWebKit, EntryPoint = "webkit_web_view_backend_new")]
    internal static partial nint WebViewBackendNew(nint backend, nint notify, nint notifyData);

    [LibraryImport(LibWebKit, EntryPoint = "webkit_web_view_new")]
    internal static partial nint WebViewNew(nint backend);

    [LibraryImport(LibWebKit, EntryPoint = "webkit_get_major_version")]
    internal static partial uint GetMajorVersion();
}
