// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Windows.Forms.Platform.Wayland.Native;

/// <summary>
///  The interface descriptions (<c>struct wl_interface</c>) of the protocols the backend speaks, written by hand from
///  the protocol XML files (no wayland-scanner): the core interfaces are the ones libwayland-client exports; the
///  extensions (xdg-shell, viewporter, fractional-scale, cursor-shape, xdg-decoration, text-input v3, xdg-output,
///  xdg-activation) are built here once, in unmanaged memory that lives as long as the process. A message is
///  <c>name:signature:types</c>, the types naming the interface of each object and new_id argument in order. The
///  request and event opcodes are the indexes of the lists, in the order of the XML files.
/// </summary>
internal static unsafe class WlProtocols
{
    private static readonly Dictionary<string, IntPtr> s_interfaces = [];
    private static readonly object s_lock = new();

    /// <summary>The interface named <paramref name="name"/> (a core one exported by libwayland-client, or an extension).</summary>
    internal static WlInterface* Get(string name)
    {
        lock (s_lock)
        {
            if (s_interfaces.Count == 0)
            {
                Build();
            }

            return (WlInterface*)s_interfaces[name];
        }
    }

    /// <summary>The interface names this file describes (for the tests).</summary>
    internal static IReadOnlyCollection<string> Names
    {
        get
        {
            lock (s_lock)
            {
                if (s_interfaces.Count == 0)
                {
                    Build();
                }

                return [.. s_interfaces.Keys];
            }
        }
    }

    /// <summary>The core interfaces.</summary>
    internal static class Core
    {
        internal static WlInterface* Registry => Get("wl_registry");

        internal static WlInterface* Callback => Get("wl_callback");

        internal static WlInterface* Compositor => Get("wl_compositor");

        internal static WlInterface* Surface => Get("wl_surface");

        internal static WlInterface* Region => Get("wl_region");

        internal static WlInterface* Shm => Get("wl_shm");

        internal static WlInterface* ShmPool => Get("wl_shm_pool");

        internal static WlInterface* Buffer => Get("wl_buffer");

        internal static WlInterface* Seat => Get("wl_seat");

        internal static WlInterface* Pointer => Get("wl_pointer");

        internal static WlInterface* Keyboard => Get("wl_keyboard");

        internal static WlInterface* Output => Get("wl_output");

        internal static WlInterface* DataDeviceManager => Get("wl_data_device_manager");

        internal static WlInterface* DataDevice => Get("wl_data_device");

        internal static WlInterface* DataSource => Get("wl_data_source");

        internal static WlInterface* DataOffer => Get("wl_data_offer");
    }

    private static readonly string[] s_core =
    [
        "wl_display", "wl_registry", "wl_callback", "wl_compositor", "wl_surface", "wl_region", "wl_shm", "wl_shm_pool",
        "wl_buffer", "wl_seat", "wl_pointer", "wl_keyboard", "wl_touch", "wl_output", "wl_data_device_manager",
        "wl_data_device", "wl_data_source", "wl_data_offer", "wl_subcompositor", "wl_subsurface",
    ];

    /// <summary>The extensions: name, version, requests, events.</summary>
    internal static readonly (string Name, int Version, string[] Requests, string[] Events)[] Extensions =
    [
        // xdg-shell (stable).
        ("xdg_wm_base", 6,
            ["destroy::", "create_positioner:n:xdg_positioner", "get_xdg_surface:no:xdg_surface,wl_surface", "pong:u:"],
            ["ping:u:"]),
        ("xdg_positioner", 6,
            ["destroy::", "set_size:ii:", "set_anchor_rect:iiii:", "set_anchor:u:", "set_gravity:u:", "set_constraint_adjustment:u:",
             "set_offset:ii:", "set_reactive:3:", "set_parent_size:3ii:", "set_parent_configure:3u:"],
            []),
        ("xdg_surface", 6,
            ["destroy::", "get_toplevel:n:xdg_toplevel", "get_popup:n?oo:xdg_popup,xdg_surface,xdg_positioner", "set_window_geometry:iiii:", "ack_configure:u:"],
            ["configure:u:"]),
        ("xdg_toplevel", 6,
            ["destroy::", "set_parent:?o:xdg_toplevel", "set_title:s:", "set_app_id:s:", "show_window_menu:ouii:wl_seat", "move:ou:wl_seat",
             "resize:ouu:wl_seat", "set_max_size:ii:", "set_min_size:ii:", "set_maximized::", "unset_maximized::", "set_fullscreen:?o:wl_output",
             "unset_fullscreen::", "set_minimized::"],
            ["configure:iia:", "close::", "configure_bounds:4ii:", "wm_capabilities:5a:"]),
        ("xdg_popup", 6,
            ["destroy::", "grab:ou:wl_seat", "reposition:3ou:xdg_positioner"],
            ["configure:iiii:", "popup_done::", "repositioned:3u:"]),

        // viewporter (stable) and fractional-scale-v1 (staging).
        ("wp_viewporter", 1, ["destroy::", "get_viewport:no:wp_viewport,wl_surface"], []),
        ("wp_viewport", 1, ["destroy::", "set_source:ffff:", "set_destination:ii:"], []),
        ("wp_fractional_scale_manager_v1", 1, ["destroy::", "get_fractional_scale:no:wp_fractional_scale_v1,wl_surface"], []),
        ("wp_fractional_scale_v1", 1, ["destroy::"], ["preferred_scale:u:"]),

        // cursor-shape-v1 (staging).
        ("wp_cursor_shape_manager_v1", 1, ["destroy::", "get_pointer:no:wp_cursor_shape_device_v1,wl_pointer", "get_tablet_tool_v2:no:wp_cursor_shape_device_v1,"], []),
        ("wp_cursor_shape_device_v1", 1, ["destroy::", "set_shape:uu:"], []),

        // xdg-decoration-unstable-v1.
        ("zxdg_decoration_manager_v1", 1, ["destroy::", "get_toplevel_decoration:no:zxdg_toplevel_decoration_v1,xdg_toplevel"], []),
        ("zxdg_toplevel_decoration_v1", 1, ["destroy::", "set_mode:u:", "unset_mode::"], ["configure:u:"]),

        // text-input-unstable-v3.
        ("zwp_text_input_manager_v3", 1, ["destroy::", "get_text_input:no:zwp_text_input_v3,wl_seat"], []),
        ("zwp_text_input_v3", 1,
            ["destroy::", "enable::", "disable::", "set_surrounding_text:sii:", "set_text_change_cause:u:", "set_content_type:uu:",
             "set_cursor_rectangle:iiii:", "commit::"],
            ["enter:o:wl_surface", "leave:o:wl_surface", "preedit_string:?sii:", "commit_string:?s:", "delete_surrounding_text:uu:", "done:u:"]),

        // xdg-output-unstable-v1.
        ("zxdg_output_manager_v1", 3, ["destroy::", "get_xdg_output:no:zxdg_output_v1,wl_output"], []),
        ("zxdg_output_v1", 3, ["destroy::"], ["logical_position:ii:", "logical_size:ii:", "done::", "name:2s:", "description:2s:"]),

        // xdg-activation-v1 (staging).
        ("xdg_activation_v1", 1, ["destroy::", "get_activation_token:n:xdg_activation_token_v1", "activate:so:wl_surface"], []),
        ("xdg_activation_token_v1", 1, ["set_serial:uo:wl_seat", "set_app_id:s:", "set_surface:o:wl_surface", "commit::", "destroy::"], ["done:s:"]),

        // xdg-toplevel-icon-v1 and xdg-system-bell-v1 (staging).
        ("xdg_toplevel_icon_manager_v1", 1, ["destroy::", "create_icon:n:xdg_toplevel_icon_v1", "set_icon:o?o:xdg_toplevel,xdg_toplevel_icon_v1"], ["icon_size:i:", "done::"]),
        ("xdg_toplevel_icon_v1", 1, ["destroy::", "set_name:s:", "add_buffer:oi:wl_buffer"], []),
        ("xdg_system_bell_v1", 1, ["destroy::", "ring:?o:wl_surface"], []),

        // primary-selection-unstable-v1 (middle-click paste).
        ("zwp_primary_selection_device_manager_v1", 1, ["create_source:n:zwp_primary_selection_source_v1", "get_device:no:zwp_primary_selection_device_v1,wl_seat", "destroy::"], []),
        ("zwp_primary_selection_device_v1", 1, ["set_selection:?ou:zwp_primary_selection_source_v1", "destroy::"], ["data_offer:n:zwp_primary_selection_offer_v1", "selection:?o:zwp_primary_selection_offer_v1"]),
        ("zwp_primary_selection_offer_v1", 1, ["receive:sh:", "destroy::"], ["offer:s:"]),
        ("zwp_primary_selection_source_v1", 1, ["offer:s:", "destroy::"], ["send:sh:", "cancelled::"]),

        // tablet-v2 (stable): tools as the pointer; pads are described for their events only.
        ("zwp_tablet_manager_v2", 2, ["get_tablet_seat:no:zwp_tablet_seat_v2,wl_seat", "destroy::"], []),
        ("zwp_tablet_seat_v2", 2, ["destroy::"], ["tablet_added:n:zwp_tablet_v2", "tool_added:n:zwp_tablet_tool_v2", "pad_added:n:zwp_tablet_pad_v2"]),
        ("zwp_tablet_tool_v2", 2,
            ["set_cursor:u?oii:wl_surface", "destroy::"],
            ["type:u:", "hardware_serial:uu:", "hardware_id_wacom:uu:", "capability:u:", "done::", "removed::", "proximity_in:uoo:zwp_tablet_v2,wl_surface",
             "proximity_out::", "down:u:", "up::", "motion:ff:", "pressure:u:", "distance:u:", "tilt:ff:", "rotation:f:", "slider:i:", "wheel:fi:",
             "button:uuu:", "frame:u:"]),
        ("zwp_tablet_v2", 2, ["destroy::"], ["name:s:", "id:uu:", "path:s:", "done::", "removed::", "bustype:2u:"]),
        ("zwp_tablet_pad_ring_v2", 2, ["set_feedback:su:", "destroy::"], ["source:u:", "angle:f:", "stop::", "frame:u:"]),
        ("zwp_tablet_pad_strip_v2", 2, ["set_feedback:su:", "destroy::"], ["source:u:", "position:u:", "stop::", "frame:u:"]),
        ("zwp_tablet_pad_dial_v2", 2, ["set_feedback:su:", "destroy::"], ["delta:i:", "frame:u:"]),
        ("zwp_tablet_pad_group_v2", 2, ["destroy::"],
            ["buttons:a:", "ring:n:zwp_tablet_pad_ring_v2", "strip:n:zwp_tablet_pad_strip_v2", "modes:u:", "done::", "mode_switch:uuu:", "dial:2n:zwp_tablet_pad_dial_v2"]),
        ("zwp_tablet_pad_v2", 2,
            ["set_feedback:usu:", "destroy::"],
            ["group:n:zwp_tablet_pad_group_v2", "path:s:", "buttons:u:", "done::", "button:uuu:", "enter:uoo:zwp_tablet_v2,wl_surface", "leave:uo:wl_surface", "removed::"]),

        // ext-image-copy-capture-v1 and ext-image-capture-source-v1 (staging): screen capture.
        ("ext_image_capture_source_v1", 1, ["destroy::"], []),
        ("ext_output_image_capture_source_manager_v1", 1, ["create_source:no:ext_image_capture_source_v1,wl_output", "destroy::"], []),
        ("ext_image_copy_capture_manager_v1", 1,
            ["create_session:nou:ext_image_copy_capture_session_v1,ext_image_capture_source_v1", "create_pointer_cursor_session:noo:ext_image_copy_capture_cursor_session_v1,ext_image_capture_source_v1,wl_pointer", "destroy::"],
            []),
        ("ext_image_copy_capture_session_v1", 1, ["create_frame:n:ext_image_copy_capture_frame_v1", "destroy::"], ["buffer_size:uu:", "shm_format:u:", "dmabuf_device:a:", "dmabuf_format:ua:", "done::", "stopped::"]),
        ("ext_image_copy_capture_frame_v1", 1, ["destroy::", "attach_buffer:o:wl_buffer", "damage_buffer:iiii:", "capture::"], ["transform:u:", "damage:iiii:", "presentation_time:uuu:", "ready::", "failed:u:"]),
        ("ext_image_copy_capture_cursor_session_v1", 1, ["destroy::", "get_capture_session:n:ext_image_copy_capture_session_v1"], ["enter::", "leave::", "position:ii:", "hotspot:ii:"]),

        // The virtual input devices of wlroots compositors (sway): the tests type and click with them.
        ("zwp_virtual_keyboard_manager_v1", 1, ["create_virtual_keyboard:on:wl_seat,zwp_virtual_keyboard_v1"], []),
        ("zwp_virtual_keyboard_v1", 1, ["keymap:uhu:", "key:uuu:", "modifiers:uuuu:", "destroy::"], []),
        ("zwlr_virtual_pointer_manager_v1", 1, ["create_virtual_pointer:?on:wl_seat,zwlr_virtual_pointer_v1", "destroy::"], []),
        ("zwlr_virtual_pointer_v1", 1,
            ["motion:uff:", "motion_absolute:uuuuu:", "button:uuu:", "axis:uuf:", "frame::", "axis_source:u:", "axis_stop:uu:", "axis_discrete:uufi:", "destroy::"],
            []),

        // KWin's fake input (the tests' input on KWin, which advertises it with KWIN_WAYLAND_NO_PERMISSION_CHECKS=1).
        ("org_kde_kwin_fake_input", 4,
            ["authenticate:ss:", "pointer_motion:ff:", "button:uu:", "axis:uf:", "touch_down:2uff:", "touch_motion:2uff:", "touch_up:2u:", "touch_cancel:2:",
             "touch_frame:2:", "pointer_motion_absolute:3ff:", "keyboard_key:4uu:"],
            []),

        // wlr-screencopy (screen capture, and the tests read the screen back).
        ("zwlr_screencopy_manager_v1", 1, ["capture_output:nio:zwlr_screencopy_frame_v1,wl_output", "capture_output_region:nioiiii:zwlr_screencopy_frame_v1,wl_output", "destroy::"], []),
        ("zwlr_screencopy_frame_v1", 1, ["copy:o:wl_buffer", "destroy::"], ["buffer:uuuu:", "flags:u:", "ready:uuu:", "failed::"]),
    ];

    private static void Build()
    {
        foreach (string name in s_core)
        {
            s_interfaces[name] = (IntPtr)WaylandClient.CoreInterface(name + "_interface");
        }

        // First the structures (zeroed), so that the messages can point at any interface (cycles included).
        foreach ((string name, _, _, _) in Extensions)
        {
            s_interfaces[name] = (IntPtr)NativeMemory.AllocZeroed((nuint)sizeof(WlInterface));
        }

        foreach ((string name, int version, string[] requests, string[] events) in Extensions)
        {
            WlInterface* iface = (WlInterface*)s_interfaces[name];
            iface->Name = Utf8(name);
            iface->Version = version;
            iface->MethodCount = requests.Length;
            iface->Methods = Messages(requests);
            iface->EventCount = events.Length;
            iface->Events = Messages(events);
        }
    }

    private static WlMessage* Messages(string[] messages)
    {
        if (messages.Length == 0)
        {
            return null;
        }

        WlMessage* result = (WlMessage*)NativeMemory.AllocZeroed((nuint)(sizeof(WlMessage) * messages.Length));
        for (int i = 0; i < messages.Length; i++)
        {
            string[] parts = messages[i].Split(':');
            string signature = parts[1];
            string[] typeNames = parts[2].Length == 0 ? [] : parts[2].Split(',');
            int argumentCount = 0;
            foreach (char c in signature)
            {
                if (c is not ('?' or (>= '0' and <= '9')))
                {
                    argumentCount++;
                }
            }

            WlInterface** types = (WlInterface**)NativeMemory.AllocZeroed((nuint)(sizeof(IntPtr) * Math.Max(1, argumentCount)));
            int argument = 0;
            int typeIndex = 0;
            foreach (char c in signature)
            {
                if (c is '?' or (>= '0' and <= '9'))
                {
                    continue;
                }

                if (c is 'o' or 'n')
                {
                    string typeName = typeIndex < typeNames.Length ? typeNames[typeIndex] : string.Empty;
                    typeIndex++;
                    if (typeName.Length > 0)
                    {
                        types[argument] = (WlInterface*)s_interfaces[typeName];
                    }
                }

                argument++;
            }

            result[i] = new WlMessage { Name = Utf8(parts[0]), Signature = Utf8(signature), Types = types };
        }

        return result;
    }

    private static byte* Utf8(string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        byte* result = (byte*)NativeMemory.Alloc((nuint)bytes.Length + 1);
        bytes.CopyTo(new Span<byte>(result, bytes.Length));
        result[bytes.Length] = 0;
        return result;
    }
}
