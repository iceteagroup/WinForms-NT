// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#pragma warning disable IDE1006 // the native functions keep their C names

using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
/// The GStreamer 1.x and GLib functions the GStreamer backend calls, resolved at run time from the system's libraries
/// (nothing is loaded when GStreamer is missing). Only non-variadic functions are used, through function pointers, so
/// the backend is trimming- and NativeAOT-safe.
/// </summary>
internal static unsafe class GstApi
{
    internal const int StateNull = 1;
    internal const int StatePaused = 3;
    internal const int StatePlaying = 4;
    internal const int FormatTime = 3;
    internal const int SeekFlagFlush = 1;
    internal const int SeekFlagAccurate = 2;
    internal const int SeekTypeSet = 1;
    internal const int SeekTypeNone = 0;
    internal const int MessageEos = 1 << 0;
    internal const int MessageError = 1 << 1;
    internal const int MessageTag = 1 << 3;
    internal const int MessageBuffering = 1 << 5;
    internal const int MessageDurationChanged = 1 << 20;
    internal const int MessageAsyncDone = 1 << 21;
    internal const nuint TypeBoolean = 5 << 2;
    internal const nuint TypeInt = 6 << 2;
    internal const nuint TypeFloat = 14 << 2;
    internal const nuint TypeDouble = 15 << 2;
    internal const nuint TypeString = 16 << 2;

    /// <summary>Offset of <c>GstMessage.type</c> (after the 64-byte <c>GstMiniObject</c>).</summary>
    internal const int MessageTypeOffset = 64;

    /// <summary>Offset of <c>GstBuffer.pts</c>.</summary>
    internal const int BufferPtsOffset = 72;

    /// <summary>Offset of <c>GstBuffer.duration</c>.</summary>
    internal const int BufferDurationOffset = 88;

    /// <summary>Offset of <c>GstBuffer.offset</c> (the byte offset of the data in the source).</summary>
    internal const int BufferOffsetOffset = 96;

    /// <summary><c>GST_PLAY_FLAG_TEXT</c> of playbin's <c>flags</c>.</summary>
    internal const uint PlayFlagText = 1 << 2;

    private static readonly object s_lock = new();
    private static bool s_loaded;
    private static string? s_error;

    // GLib / GObject
    internal static delegate* unmanaged<nint, byte*, nint, void> g_object_set_property;
    internal static delegate* unmanaged<nint, byte*, nint, void> g_object_get_property;
    internal static delegate* unmanaged<nint, nuint, nint> g_value_init;
    internal static delegate* unmanaged<nint, void> g_value_unset;
    internal static delegate* unmanaged<nint, byte*, void> g_value_set_string;
    internal static delegate* unmanaged<nint, double, void> g_value_set_double;
    internal static delegate* unmanaged<nint, float, void> g_value_set_float;
    internal static delegate* unmanaged<nint, int, void> g_value_set_boolean;
    internal static delegate* unmanaged<nint, nint, void> g_value_set_object;
    internal static delegate* unmanaged<nint, nint> g_value_dup_object;
    internal static delegate* unmanaged<nint, int> g_value_get_int;
    internal static delegate* unmanaged<nint, int, void> g_value_set_int;
    internal static delegate* unmanaged<nint, nint> g_value_get_boxed;
    internal static delegate* unmanaged<nint, uint> g_value_get_flags;
    internal static delegate* unmanaged<nint, uint, void> g_value_set_flags;
    internal static delegate* unmanaged<nint, byte*, nint> g_object_class_find_property;
    internal static delegate* unmanaged<byte*, nuint, uint> g_signal_lookup;
    internal static delegate* unmanaged<nint, uint, uint, nint, void> g_signal_emitv;
    internal static delegate* unmanaged<nint, void> g_error_free;
    internal static delegate* unmanaged<nint, void> g_free;

    // GStreamer core
    internal static delegate* unmanaged<int*, nint, nint*, int> gst_init_check;
    internal static delegate* unmanaged<byte*, byte*, nint> gst_element_factory_make;
    internal static delegate* unmanaged<nint, int, int> gst_element_set_state;
    internal static delegate* unmanaged<nint, nint> gst_element_get_bus;
    internal static delegate* unmanaged<nint, ulong, int, nint> gst_bus_timed_pop_filtered;
    internal static delegate* unmanaged<nint, int, void> gst_bus_set_flushing;
    internal static delegate* unmanaged<nint, void> gst_mini_object_unref;
    internal static delegate* unmanaged<nint, void> gst_object_unref;
    internal static delegate* unmanaged<nint, nint*, nint*, void> gst_message_parse_error;
    internal static delegate* unmanaged<nint, int*, void> gst_message_parse_buffering;
    internal static delegate* unmanaged<nint, int, long*, int> gst_element_query_position;
    internal static delegate* unmanaged<nint, int, long*, int> gst_element_query_duration;
    internal static delegate* unmanaged<nint, double, int, int, int, long, int, long, int> gst_element_seek;
    internal static delegate* unmanaged<byte*, nint> gst_caps_from_string;
    internal static delegate* unmanaged<nint, nint> gst_sample_get_buffer;
    internal static delegate* unmanaged<nint, nint> gst_sample_get_caps;
    internal static delegate* unmanaged<nint, uint, nint> gst_caps_get_structure;
    internal static delegate* unmanaged<nint, byte*, int*, int> gst_structure_get_int;
    internal static delegate* unmanaged<nint, nint, int, int> gst_buffer_map;
    internal static delegate* unmanaged<nint, nint, void> gst_buffer_unmap;
    internal static delegate* unmanaged<uint> gst_resource_error_quark;
    internal static delegate* unmanaged<uint> gst_stream_error_quark;
    internal static delegate* unmanaged<nint, byte*, nint*, int> gst_tag_list_get_string;
    internal static delegate* unmanaged<nint, nuint, nint, nint> gst_buffer_new_allocate;
    internal static delegate* unmanaged<nint, nuint, void*, nuint, nuint> gst_buffer_fill;
    internal static delegate* unmanaged<nint, byte*, nint, nint, nint, int, nuint> g_signal_connect_data;
    internal static delegate* unmanaged<nuint> gst_tag_list_get_type;
    internal static delegate* unmanaged<nint, nint*, void> gst_message_parse_tag;
    internal static delegate* unmanaged<nint, int> gst_tag_list_get_scope;
    internal static delegate* unmanaged<nint, byte*, nint*, int> gst_tag_list_get_sample;

    // GStreamer app library
    internal static delegate* unmanaged<nint, nint, nint, nint, void> gst_app_sink_set_callbacks;
    internal static delegate* unmanaged<nint, nint> gst_app_sink_pull_sample;
    internal static delegate* unmanaged<nint, nint> gst_app_sink_pull_preroll;
    internal static delegate* unmanaged<nint, nint, void> gst_app_sink_set_caps;
    internal static delegate* unmanaged<nint, uint, void> gst_app_sink_set_max_buffers;
    internal static delegate* unmanaged<nint, int, void> gst_app_sink_set_drop;
    internal static delegate* unmanaged<nint, nint, nint, nint, void> gst_app_src_set_callbacks;
    internal static delegate* unmanaged<nint, nint, int> gst_app_src_push_buffer;
    internal static delegate* unmanaged<nint, int> gst_app_src_end_of_stream;
    internal static delegate* unmanaged<nint, long, void> gst_app_src_set_size;
    internal static delegate* unmanaged<nint, int, void> gst_app_src_set_stream_type;

    /// <summary>Loads and initializes GStreamer once; returns null, or why it is not available.</summary>
    internal static string? EnsureLoaded()
    {
        lock (s_lock)
        {
            if (!s_loaded)
            {
                s_loaded = true;
                s_error = Load();
            }

            return s_error;
        }
    }

    private static string? Load()
    {
        string[] gst, app, gobject, glib;
        if (OperatingSystem.IsWindows())
        {
            (gst, app, gobject, glib) = (["gstreamer-1.0-0.dll"], ["gstapp-1.0-0.dll"], ["gobject-2.0-0.dll"], ["glib-2.0-0.dll"]);
        }
        else if (OperatingSystem.IsMacOS())
        {
            (gst, app, gobject, glib) = (["libgstreamer-1.0.0.dylib", "/Library/Frameworks/GStreamer.framework/Libraries/libgstreamer-1.0.0.dylib"], ["libgstapp-1.0.0.dylib", "/Library/Frameworks/GStreamer.framework/Libraries/libgstapp-1.0.0.dylib"], ["libgobject-2.0.0.dylib", "/Library/Frameworks/GStreamer.framework/Libraries/libgobject-2.0.0.dylib"], ["libglib-2.0.0.dylib", "/Library/Frameworks/GStreamer.framework/Libraries/libglib-2.0.0.dylib"]);
        }
        else
        {
            (gst, app, gobject, glib) = (["libgstreamer-1.0.so.0"], ["libgstapp-1.0.so.0"], ["libgobject-2.0.so.0"], ["libglib-2.0.so.0"]);
        }

        if (TryLoad(gst) is not { } gstLib)
        {
            return OperatingSystem.IsLinux()
                ? "WinForms-NT: GStreamer is not installed, so media cannot play. Install GStreamer 1.x with its base and good plugins (Debian/Ubuntu: gstreamer1.0-plugins-base gstreamer1.0-plugins-good; Fedora: gstreamer1-plugins-base gstreamer1-plugins-good)."
                : "WinForms-NT: GStreamer 1.x was not found, so media cannot play.";
        }

        if (TryLoad(app) is not { } appLib || TryLoad(gobject) is not { } gobjectLib || TryLoad(glib) is not { } glibLib)
        {
            return "WinForms-NT: GStreamer's base libraries (gstreamer1.0-plugins-base: libgstapp) or GLib were not found, so media cannot play.";
        }

        try
        {
            g_object_set_property = (delegate* unmanaged<nint, byte*, nint, void>)Get(gobjectLib, "g_object_set_property");
            g_object_get_property = (delegate* unmanaged<nint, byte*, nint, void>)Get(gobjectLib, "g_object_get_property");
            g_value_init = (delegate* unmanaged<nint, nuint, nint>)Get(gobjectLib, "g_value_init");
            g_value_unset = (delegate* unmanaged<nint, void>)Get(gobjectLib, "g_value_unset");
            g_value_set_string = (delegate* unmanaged<nint, byte*, void>)Get(gobjectLib, "g_value_set_string");
            g_value_set_double = (delegate* unmanaged<nint, double, void>)Get(gobjectLib, "g_value_set_double");
            g_value_set_float = (delegate* unmanaged<nint, float, void>)Get(gobjectLib, "g_value_set_float");
            g_value_set_boolean = (delegate* unmanaged<nint, int, void>)Get(gobjectLib, "g_value_set_boolean");
            g_value_set_object = (delegate* unmanaged<nint, nint, void>)Get(gobjectLib, "g_value_set_object");
            g_value_dup_object = (delegate* unmanaged<nint, nint>)Get(gobjectLib, "g_value_dup_object");
            g_value_get_int = (delegate* unmanaged<nint, int>)Get(gobjectLib, "g_value_get_int");
            g_value_set_int = (delegate* unmanaged<nint, int, void>)Get(gobjectLib, "g_value_set_int");
            g_value_get_boxed = (delegate* unmanaged<nint, nint>)Get(gobjectLib, "g_value_get_boxed");
            g_value_get_flags = (delegate* unmanaged<nint, uint>)Get(gobjectLib, "g_value_get_flags");
            g_value_set_flags = (delegate* unmanaged<nint, uint, void>)Get(gobjectLib, "g_value_set_flags");
            g_object_class_find_property = (delegate* unmanaged<nint, byte*, nint>)Get(gobjectLib, "g_object_class_find_property");
            g_signal_lookup = (delegate* unmanaged<byte*, nuint, uint>)Get(gobjectLib, "g_signal_lookup");
            g_signal_emitv = (delegate* unmanaged<nint, uint, uint, nint, void>)Get(gobjectLib, "g_signal_emitv");
            g_error_free = (delegate* unmanaged<nint, void>)Get(glibLib, "g_error_free");
            g_free = (delegate* unmanaged<nint, void>)Get(glibLib, "g_free");

            gst_init_check = (delegate* unmanaged<int*, nint, nint*, int>)Get(gstLib, "gst_init_check");
            gst_element_factory_make = (delegate* unmanaged<byte*, byte*, nint>)Get(gstLib, "gst_element_factory_make");
            gst_element_set_state = (delegate* unmanaged<nint, int, int>)Get(gstLib, "gst_element_set_state");
            gst_element_get_bus = (delegate* unmanaged<nint, nint>)Get(gstLib, "gst_element_get_bus");
            gst_bus_timed_pop_filtered = (delegate* unmanaged<nint, ulong, int, nint>)Get(gstLib, "gst_bus_timed_pop_filtered");
            gst_bus_set_flushing = (delegate* unmanaged<nint, int, void>)Get(gstLib, "gst_bus_set_flushing");
            gst_mini_object_unref = (delegate* unmanaged<nint, void>)Get(gstLib, "gst_mini_object_unref");
            gst_object_unref = (delegate* unmanaged<nint, void>)Get(gstLib, "gst_object_unref");
            gst_message_parse_error = (delegate* unmanaged<nint, nint*, nint*, void>)Get(gstLib, "gst_message_parse_error");
            gst_message_parse_buffering = (delegate* unmanaged<nint, int*, void>)Get(gstLib, "gst_message_parse_buffering");
            gst_element_query_position = (delegate* unmanaged<nint, int, long*, int>)Get(gstLib, "gst_element_query_position");
            gst_element_query_duration = (delegate* unmanaged<nint, int, long*, int>)Get(gstLib, "gst_element_query_duration");
            gst_element_seek = (delegate* unmanaged<nint, double, int, int, int, long, int, long, int>)Get(gstLib, "gst_element_seek");
            gst_caps_from_string = (delegate* unmanaged<byte*, nint>)Get(gstLib, "gst_caps_from_string");
            gst_sample_get_buffer = (delegate* unmanaged<nint, nint>)Get(gstLib, "gst_sample_get_buffer");
            gst_sample_get_caps = (delegate* unmanaged<nint, nint>)Get(gstLib, "gst_sample_get_caps");
            gst_caps_get_structure = (delegate* unmanaged<nint, uint, nint>)Get(gstLib, "gst_caps_get_structure");
            gst_structure_get_int = (delegate* unmanaged<nint, byte*, int*, int>)Get(gstLib, "gst_structure_get_int");
            gst_buffer_map = (delegate* unmanaged<nint, nint, int, int>)Get(gstLib, "gst_buffer_map");
            gst_buffer_unmap = (delegate* unmanaged<nint, nint, void>)Get(gstLib, "gst_buffer_unmap");
            gst_resource_error_quark = (delegate* unmanaged<uint>)Get(gstLib, "gst_resource_error_quark");
            gst_stream_error_quark = (delegate* unmanaged<uint>)Get(gstLib, "gst_stream_error_quark");
            gst_tag_list_get_string = (delegate* unmanaged<nint, byte*, nint*, int>)Get(gstLib, "gst_tag_list_get_string");
            gst_buffer_new_allocate = (delegate* unmanaged<nint, nuint, nint, nint>)Get(gstLib, "gst_buffer_new_allocate");
            gst_buffer_fill = (delegate* unmanaged<nint, nuint, void*, nuint, nuint>)Get(gstLib, "gst_buffer_fill");
            g_signal_connect_data = (delegate* unmanaged<nint, byte*, nint, nint, nint, int, nuint>)Get(gobjectLib, "g_signal_connect_data");
            gst_tag_list_get_type = (delegate* unmanaged<nuint>)Get(gstLib, "gst_tag_list_get_type");
            gst_message_parse_tag = (delegate* unmanaged<nint, nint*, void>)Get(gstLib, "gst_message_parse_tag");
            gst_tag_list_get_scope = (delegate* unmanaged<nint, int>)Get(gstLib, "gst_tag_list_get_scope");
            gst_tag_list_get_sample = (delegate* unmanaged<nint, byte*, nint*, int>)Get(gstLib, "gst_tag_list_get_sample");

            gst_app_sink_set_callbacks = (delegate* unmanaged<nint, nint, nint, nint, void>)Get(appLib, "gst_app_sink_set_callbacks");
            gst_app_sink_pull_sample = (delegate* unmanaged<nint, nint>)Get(appLib, "gst_app_sink_pull_sample");
            gst_app_sink_pull_preroll = (delegate* unmanaged<nint, nint>)Get(appLib, "gst_app_sink_pull_preroll");
            gst_app_sink_set_caps = (delegate* unmanaged<nint, nint, void>)Get(appLib, "gst_app_sink_set_caps");
            gst_app_sink_set_max_buffers = (delegate* unmanaged<nint, uint, void>)Get(appLib, "gst_app_sink_set_max_buffers");
            gst_app_sink_set_drop = (delegate* unmanaged<nint, int, void>)Get(appLib, "gst_app_sink_set_drop");
            gst_app_src_set_callbacks = (delegate* unmanaged<nint, nint, nint, nint, void>)Get(appLib, "gst_app_src_set_callbacks");
            gst_app_src_push_buffer = (delegate* unmanaged<nint, nint, int>)Get(appLib, "gst_app_src_push_buffer");
            gst_app_src_end_of_stream = (delegate* unmanaged<nint, int>)Get(appLib, "gst_app_src_end_of_stream");
            gst_app_src_set_size = (delegate* unmanaged<nint, long, void>)Get(appLib, "gst_app_src_set_size");
            gst_app_src_set_stream_type = (delegate* unmanaged<nint, int, void>)Get(appLib, "gst_app_src_set_stream_type");
        }
        catch (EntryPointNotFoundException e)
        {
            return "WinForms-NT: the GStreamer libraries found are not GStreamer 1.x (" + e.Message + ").";
        }

        nint error = 0;
        if (gst_init_check(null, 0, &error) == 0)
        {
            string message = ErrorMessage(error) ?? "unknown error";
            g_error_free(error);
            return "WinForms-NT: GStreamer could not be initialized: " + message;
        }

        return null;
    }

    private static nint? TryLoad(string[] names)
    {
        foreach (string name in names)
        {
            if (NativeLibrary.TryLoad(name, out nint handle))
            {
                return handle;
            }
        }

        return null;
    }

    private static nint Get(nint library, string name) =>
        NativeLibrary.TryGetExport(library, name, out nint address) ? address : throw new EntryPointNotFoundException(name);

    /// <summary>The message of a <c>GError</c> (domain at 0, code at 4, message at 8).</summary>
    internal static string? ErrorMessage(nint error) => error == 0 ? null : Marshal.PtrToStringUTF8(*(nint*)(error + 8));

    /// <summary>A UTF-8, null-terminated copy of a string, for the duration of a call.</summary>
    internal static byte[] Utf8(string value)
    {
        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(value) + 1];
        Encoding.UTF8.GetBytes(value, 0, value.Length, bytes, 0);
        return bytes;
    }

    /// <summary>Sets a string property of a GObject.</summary>
    internal static void SetString(nint obj, string name, string value)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeString);
        fixed (byte* s = Utf8(value))
        {
            g_value_set_string((nint)(&v), s);
        }

        SetProperty(obj, name, &v);
    }

    /// <summary>Sets a double property of a GObject.</summary>
    internal static void SetDouble(nint obj, string name, double value)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeDouble);
        g_value_set_double((nint)(&v), value);
        SetProperty(obj, name, &v);
    }

    /// <summary>Sets a boolean property of a GObject.</summary>
    internal static void SetBoolean(nint obj, string name, bool value)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeBoolean);
        g_value_set_boolean((nint)(&v), value ? 1 : 0);
        SetProperty(obj, name, &v);
    }

    /// <summary>Sets a float property of a GObject.</summary>
    internal static void SetFloat(nint obj, string name, float value)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeFloat);
        g_value_set_float((nint)(&v), value);
        SetProperty(obj, name, &v);
    }

    /// <summary>Sets an object property of a GObject (the value has the object's own type, which the property's type accepts).</summary>
    internal static void SetObject(nint obj, string name, nint value)
    {
        GValue v = default;
        nuint type = **(nuint**)value; // G_OBJECT_TYPE: instance->g_class->g_type
        g_value_init((nint)(&v), type);
        g_value_set_object((nint)(&v), value);
        SetProperty(obj, name, &v);
    }

    /// <summary>Gets an object property of a GObject: a new reference that the caller releases, or 0.</summary>
    internal static nint GetObject(nint obj, string name)
    {
        nuint type = PropertyType(obj, name);
        if (type == 0)
        {
            return 0;
        }

        GValue v = default;
        g_value_init((nint)(&v), type);
        fixed (byte* n = Utf8(name))
        {
            g_object_get_property(obj, n, (nint)(&v));
        }

        nint result = g_value_dup_object((nint)(&v));
        g_value_unset((nint)(&v));
        return result;
    }

    /// <summary>Gets an int property of a GObject.</summary>
    internal static int GetInt(nint obj, string name)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeInt);
        fixed (byte* n = Utf8(name))
        {
            g_object_get_property(obj, n, (nint)(&v));
        }

        int result = g_value_get_int((nint)(&v));
        g_value_unset((nint)(&v));
        return result;
    }

    /// <summary>Sets an int property of a GObject.</summary>
    internal static void SetInt(nint obj, string name, int value)
    {
        GValue v = default;
        g_value_init((nint)(&v), TypeInt);
        g_value_set_int((nint)(&v), value);
        SetProperty(obj, name, &v);
    }

    /// <summary>Gets a flags property of a GObject (its type is the property's own flags type).</summary>
    internal static uint GetFlags(nint obj, string name)
    {
        nuint type = PropertyType(obj, name);
        if (type == 0)
        {
            return 0;
        }

        GValue v = default;
        g_value_init((nint)(&v), type);
        fixed (byte* n = Utf8(name))
        {
            g_object_get_property(obj, n, (nint)(&v));
        }

        uint result = g_value_get_flags((nint)(&v));
        g_value_unset((nint)(&v));
        return result;
    }

    /// <summary>Sets a flags property of a GObject.</summary>
    internal static void SetFlags(nint obj, string name, uint value)
    {
        nuint type = PropertyType(obj, name);
        if (type == 0)
        {
            return;
        }

        GValue v = default;
        g_value_init((nint)(&v), type);
        g_value_set_flags((nint)(&v), value);
        SetProperty(obj, name, &v);
    }

    /// <summary>The value type of a GObject property (<c>GParamSpec.value_type</c>), or 0.</summary>
    private static nuint PropertyType(nint obj, string name)
    {
        fixed (byte* n = Utf8(name))
        {
            nint spec = g_object_class_find_property(*(nint*)obj, n); // G_OBJECT_GET_CLASS
            return spec == 0 ? 0 : *(nuint*)(spec + 24); // GTypeInstance, name, flags (padded), value_type
        }
    }

    /// <summary>
    ///  Emits an action signal of a GObject that takes an int and returns a boxed value (playbin's
    ///  <c>get-*-tags</c>): through <c>g_signal_emitv</c>, which is not variadic. Returns the boxed pointer (owned by
    ///  the caller), or 0.
    /// </summary>
    internal static nint EmitIntToBoxed(nint obj, string signal, int argument, nuint returnType)
    {
        nuint type = **(nuint**)obj;
        uint id;
        fixed (byte* s = Utf8(signal))
        {
            id = g_signal_lookup(s, type);
        }

        if (id == 0)
        {
            return 0;
        }

        GValue* args = stackalloc GValue[2];
        args[0] = default;
        args[1] = default;
        g_value_init((nint)(&args[0]), type);
        g_value_set_object((nint)(&args[0]), obj);
        g_value_init((nint)(&args[1]), TypeInt);
        g_value_set_int((nint)(&args[1]), argument);
        GValue result = default;
        g_value_init((nint)(&result), returnType);
        g_signal_emitv((nint)args, id, 0, (nint)(&result));
        nint boxed = g_value_get_boxed((nint)(&result));

        // The returned value is owned by the GValue: keep a reference by not unsetting it (the caller unrefs the boxed).
        g_value_unset((nint)(&args[0]));
        g_value_unset((nint)(&args[1]));
        return boxed;
    }

    /// <summary>A string tag of a <c>GstTagList</c>, or null.</summary>
    internal static string? TagString(nint tags, string tag)
    {
        if (tags == 0)
        {
            return null;
        }

        nint value = 0;
        fixed (byte* t = Utf8(tag))
        {
            if (gst_tag_list_get_string(tags, t, &value) == 0 || value == 0)
            {
                return null;
            }
        }

        string? result = Marshal.PtrToStringUTF8(value);
        g_free(value);
        return result;
    }

    private static void SetProperty(nint obj, string name, GValue* value)
    {
        fixed (byte* n = Utf8(name))
        {
            g_object_set_property(obj, n, (nint)value);
        }

        g_value_unset((nint)value);
    }

    /// <summary>GLib's <c>GValue</c>: a type and two 64-bit data words.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct GValue
    {
        public nuint Type;
        public ulong Data0;
        public ulong Data1;
    }
}
