// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.Wayland.Native;

/// <summary>
///  The libwayland-client entry points the backend uses. The library is loaded when the first call is made
///  (<see cref="LibraryImportAttribute"/> binds lazily), so the assembly loads where Wayland is missing. Requests are
///  sent with <c>wl_proxy_marshal_array_flags</c> (libwayland 1.20 and later: no C varargs) and events are received by
///  one dispatcher per proxy (<c>wl_proxy_add_dispatcher</c>), so no listener structures are generated.
/// </summary>
internal static unsafe partial class WaylandClient
{
    internal const string Library = "libwayland-client.so.0";

    /// <summary><c>WL_MARSHAL_FLAG_DESTROY</c>: the request destroys the proxy.</summary>
    internal const uint MarshalFlagDestroy = 1;

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr wl_display_connect(string? name);

    [LibraryImport(Library)]
    internal static partial void wl_display_disconnect(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_get_fd(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_dispatch_pending(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_prepare_read(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_read_events(IntPtr display);

    [LibraryImport(Library)]
    internal static partial void wl_display_cancel_read(IntPtr display);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int wl_display_flush(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_roundtrip(IntPtr display);

    [LibraryImport(Library)]
    internal static partial int wl_display_get_error(IntPtr display);

    [LibraryImport(Library)]
    internal static partial uint wl_display_get_protocol_error(IntPtr display, out IntPtr iface, out uint id);

    [LibraryImport(Library)]
    internal static partial IntPtr wl_proxy_marshal_array_flags(IntPtr proxy, uint opcode, WlInterface* iface, uint version, uint flags, WlArgument* args);

    [LibraryImport(Library)]
    internal static partial int wl_proxy_add_dispatcher(IntPtr proxy, delegate* unmanaged<IntPtr, IntPtr, uint, WlMessage*, WlArgument*, int> dispatcher, IntPtr dispatcherData, IntPtr data);

    [LibraryImport(Library)]
    internal static partial void wl_proxy_destroy(IntPtr proxy);

    [LibraryImport(Library)]
    internal static partial uint wl_proxy_get_version(IntPtr proxy);

    [LibraryImport(Library)]
    internal static partial uint wl_proxy_get_id(IntPtr proxy);

    /// <summary>The address of an interface description that libwayland-client exports (<c>wl_surface_interface</c>...).</summary>
    internal static WlInterface* CoreInterface(string name)
    {
        IntPtr library = NativeLibrary.Load(Library);
        return (WlInterface*)NativeLibrary.GetExport(library, name);
    }
}

/// <summary><c>union wl_argument</c>: one argument of a request or an event.</summary>
[StructLayout(LayoutKind.Explicit, Size = 8)]
internal struct WlArgument
{
    [FieldOffset(0)]
    internal int I;

    [FieldOffset(0)]
    internal uint U;

    [FieldOffset(0)]
    internal IntPtr P;
}

/// <summary><c>struct wl_message</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WlMessage
{
    internal byte* Name;
    internal byte* Signature;
    internal WlInterface** Types;
}

/// <summary><c>struct wl_interface</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WlInterface
{
    internal byte* Name;
    internal int Version;
    internal int MethodCount;
    internal WlMessage* Methods;
    internal int EventCount;
    internal WlMessage* Events;
}

/// <summary><c>struct wl_array</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct WlArray
{
    internal nuint Size;
    internal nuint Alloc;
    internal void* Data;
}

/// <summary>The libc calls of the event loop and the shared memory buffers.</summary>
internal static unsafe partial class LibC
{
    private const string Library = "libc";

    internal const short POLLIN = 0x001;
    internal const short POLLOUT = 0x004;
    internal const short POLLERR = 0x008;
    internal const short POLLHUP = 0x010;
    internal const int EFD_CLOEXEC = 0x80000;
    internal const int EFD_NONBLOCK = 0x800;
    internal const uint MFD_CLOEXEC = 1;
    internal const uint MFD_ALLOW_SEALING = 2;
    internal const int PROT_READ = 1;
    internal const int PROT_WRITE = 2;
    internal const int MAP_SHARED = 1;
    internal const int MAP_PRIVATE = 2;
    internal const int O_CLOEXEC = 0x80000;
    internal const int O_NONBLOCK = 0x800;
    internal const int EAGAIN = 11;
    internal const int EINTR = 4;

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int poll(PollFd* fds, nuint count, int timeout);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int eventfd(uint initial, int flags);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial nint read(int fd, void* buffer, nuint count);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial nint write(int fd, void* buffer, nuint count);

    [LibraryImport(Library)]
    internal static partial int close(int fd);

    [LibraryImport(Library, SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int memfd_create(string name, uint flags);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int ftruncate(int fd, long length);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial void* mmap(void* address, nuint length, int protection, int flags, int fd, long offset);

    [LibraryImport(Library)]
    internal static partial int munmap(void* address, nuint length);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int pipe2(int* fds, int flags);

    [LibraryImport(Library, SetLastError = true)]
    internal static partial int gethostname(byte* name, nuint length);
}

/// <summary><c>struct pollfd</c>.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PollFd
{
    internal int Fd;
    internal short Events;
    internal short Revents;
}
