// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

// The native API used by the WebKitGTK host. Only what WebKitGtkWebView needs, from:
//   libglib-2.0 / libgobject-2.0  main loop, signals, memory
//   libgtk-3 / libgdk-3           the offscreen window that holds the web view, its input events
//   libcairo                      the frames of that window and the snapshots of the page
//   libwebkit2gtk-4.1             WebKitWebView and friends (WebKitGTK 2.40+ API for GTK 3)
//   libjavascriptcoregtk-4.1      JSCValue results of scripts and script messages
//   libsoup-3.0                   POST requests of WebBrowser.Navigate (WebKitPost)
// Pointers to GObjects are nint. Strings passed in are UTF-8; strings returned are owned by the callee unless noted.

internal static unsafe partial class GLib
{
    private const string Lib = "libglib-2.0.so.0";

    [LibraryImport(Lib, EntryPoint = "g_main_context_iteration")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool MainContextIteration(nint context, [MarshalAs(UnmanagedType.I4)] bool mayBlock);

    [LibraryImport(Lib, EntryPoint = "g_main_context_pending")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool MainContextPending(nint context);

    [LibraryImport(Lib, EntryPoint = "g_strdup", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint StrDup(string text);

    [LibraryImport(Lib, EntryPoint = "g_free")]
    internal static partial void Free(nint memory);

    /// <summary>GDK redraws at 120: a function of this priority runs after the pending redraws.</summary>
    internal const int PriorityAfterRedraw = 130;

    /// <summary><c>g_idle_add_full</c>: <paramref name="function"/> (<c>gboolean (*)(gpointer)</c>) runs on a next turn of the GLib loop.</summary>
    [LibraryImport(Lib, EntryPoint = "g_idle_add_full")]
    internal static partial uint IdleAdd(int priority, nint function, nint data, nint destroyData);

    [LibraryImport(Lib, EntryPoint = "g_source_remove")]
    internal static partial int SourceRemove(uint source);

    [LibraryImport(Lib, EntryPoint = "g_log_set_handler", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial uint LogSetHandler(string domain, int levels, nint handler, nint data);

    [LibraryImport(Lib, EntryPoint = "g_log_remove_handler", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void LogRemoveHandler(string domain, uint handler);

    [LibraryImport(Lib, EntryPoint = "g_error_free")]
    internal static partial void ErrorFree(nint error);

    [LibraryImport(Lib, EntryPoint = "g_bytes_new")]
    internal static partial nint BytesNew(byte* data, nuint size);

    [LibraryImport(Lib, EntryPoint = "g_bytes_unref")]
    internal static partial void BytesUnref(nint bytes);

    [LibraryImport(Lib, EntryPoint = "g_setenv", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool SetEnv(string name, string value, [MarshalAs(UnmanagedType.I4)] bool overwrite);

    [LibraryImport(Lib, EntryPoint = "g_getenv", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint GetEnvCore(string name);

    /// <summary>A variable of the native environment (<c>g_getenv</c>; the string is not ours to free).</summary>
    internal static string? GetEnv(string name) => Marshal.PtrToStringUTF8(GetEnvCore(name));

    [LibraryImport(Lib, EntryPoint = "g_uri_to_string")]
    internal static partial nint UriToString(nint uri);

    [LibraryImport(Lib, EntryPoint = "g_list_free")]
    internal static partial void ListFree(nint list);

    [LibraryImport(Lib, EntryPoint = "g_slist_free")]
    internal static partial void SListFree(nint list);

    [LibraryImport(Lib, EntryPoint = "g_quark_to_string")]
    internal static partial nint QuarkToString(uint quark);

    /// <summary>The domain (as its quark string) and the code of a GError* (struct { GQuark domain; gint code; gchar* message; }).</summary>
    internal static (string Domain, int Code) ErrorDomainAndCode(nint error)
        => error == 0 ? (string.Empty, 0) : (Marshal.PtrToStringUTF8(QuarkToString(*(uint*)error)) ?? string.Empty, ((int*)error)[1]);

    /// <summary>The elements of a GList or GSList (struct { gpointer data; next... }: data is the first field of both).</summary>
    internal static List<nint> ListItems(nint list)
    {
        List<nint> items = [];
        for (nint node = list; node != 0; node = ((nint*)node)[1])
        {
            items.Add(((nint*)node)[0]);
        }

        return items;
    }

    /// <summary>The message of a GError* (struct { GQuark domain; gint code; gchar* message; }).</summary>
    internal static string ErrorMessage(nint error) => error == 0 ? string.Empty : Marshal.PtrToStringUTF8(((nint*)error)[1]) ?? string.Empty;

    /// <summary>Converts a string owned by the caller (to be freed with g_free).</summary>
    internal static string? TakeString(nint text)
    {
        if (text == 0)
        {
            return null;
        }

        string? value = Marshal.PtrToStringUTF8(text);
        Free(text);
        return value;
    }
}

internal static unsafe partial class GObject
{
    private const string Lib = "libgobject-2.0.so.0";

    [LibraryImport(Lib, EntryPoint = "g_signal_connect_data", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint SignalConnectData(nint instance, string detailedSignal, nint handler, nint data, nint destroyData, int connectFlags);

    [LibraryImport(Lib, EntryPoint = "g_type_name_from_instance")]
    private static partial nint TypeNameFromInstance(nint instance);

    /// <summary>The name of the class of <paramref name="instance"/>.</summary>
    internal static string? TypeName(nint instance) => Marshal.PtrToStringUTF8(TypeNameFromInstance(instance));

    [LibraryImport(Lib, EntryPoint = "g_signal_handlers_disconnect_matched")]
    internal static partial uint SignalHandlersDisconnectMatched(nint instance, int mask, uint signalId, uint detail, nint closure, nint func, nint data);

    [LibraryImport(Lib, EntryPoint = "g_signal_stop_emission_by_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void SignalStopEmissionByName(nint instance, string signal);

    [LibraryImport(Lib, EntryPoint = "g_object_ref")]
    internal static partial nint Ref(nint obj);

    [LibraryImport(Lib, EntryPoint = "g_object_unref")]
    internal static partial void Unref(nint obj);

    [StructLayout(LayoutKind.Sequential)]
    internal struct TypeQuery
    {
        public nuint Type;
        public nint Name;
        public uint ClassSize;
        public uint InstanceSize;
    }

    [LibraryImport(Lib, EntryPoint = "g_type_query")]
    internal static partial void QueryType(nuint type, TypeQuery* query);

    [LibraryImport(Lib, EntryPoint = "g_type_register_static_simple", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nuint RegisterType(nuint parent, string name, uint classSize, nint classInit, uint instanceSize, nint instanceInit, int flags);

    /// <summary><c>G_TYPE_STRING</c>.</summary>
    internal const nuint TypeString = 16 << 2;

    [LibraryImport(Lib, EntryPoint = "g_signal_lookup", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial uint SignalLookup(string name, nuint type);

    [LibraryImport(Lib, EntryPoint = "g_signal_emitv")]
    internal static partial void SignalEmit(nint* values, uint signal, uint detail, nint result);

    [LibraryImport(Lib, EntryPoint = "g_value_init")]
    internal static partial nint ValueInit(nint* value, nuint type);

    [LibraryImport(Lib, EntryPoint = "g_value_set_object")]
    internal static partial void ValueSetObject(nint* value, nint instance);

    [LibraryImport(Lib, EntryPoint = "g_value_set_string", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void ValueSetString(nint* value, string text);

    [LibraryImport(Lib, EntryPoint = "g_value_unset")]
    internal static partial void ValueUnset(nint* value);

    [LibraryImport(Lib, EntryPoint = "g_type_class_ref")]
    internal static partial nint ClassRef(nuint type);

    [LibraryImport(Lib, EntryPoint = "g_object_new_with_properties")]
    internal static partial nint NewWithProperties(nuint type, uint count, nint names, nint values);

    /// <summary>G_SIGNAL_MATCH_DATA: disconnects every handler connected with a given user data.</summary>
    internal const int SignalMatchData = 1 << 4;

    internal static void Connect(nint instance, string signal, nint handler, nint data) => SignalConnectData(instance, signal, handler, data, 0, 0);
}

internal static unsafe partial class Gtk
{
    private const string Lib = "libgtk-3.so.0";
    private const string GdkLib = "libgdk-3.so.0";

    [LibraryImport(Lib, EntryPoint = "gtk_init_check")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool InitCheck(nint argc, nint argv);

    [LibraryImport(Lib, EntryPoint = "gtk_offscreen_window_get_type")]
    internal static partial nuint OffscreenWindowGetType();

    [LibraryImport(Lib, EntryPoint = "gtk_window_get_type")]
    internal static partial nuint WindowGetType();

    [LibraryImport(Lib, EntryPoint = "gtk_window_resize")]
    internal static partial void WindowResize(nint window, int width, int height);

    [LibraryImport(Lib, EntryPoint = "gtk_container_add")]
    internal static partial void ContainerAdd(nint container, nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_show_all")]
    internal static partial void WidgetShowAll(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_hide")]
    internal static partial void WidgetHide(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_destroy")]
    internal static partial void WidgetDestroy(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_grab_focus")]
    internal static partial void WidgetGrabFocus(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_set_size_request")]
    internal static partial void WidgetSetSizeRequest(nint widget, int width, int height);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_get_window")]
    internal static partial nint WidgetGetWindow(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_get_has_tooltip")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool WidgetGetHasTooltip(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_main_do_event")]
    internal static partial void MainDoEvent(nint gdkEvent);

    [LibraryImport(Lib, EntryPoint = "gtk_settings_get_default")]
    internal static partial nint SettingsGetDefault();

    [LibraryImport(Lib, EntryPoint = "gtk_settings_set_long_property", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void SettingsSetLongProperty(nint settings, string name, nint value, string origin);

    [LibraryImport(Lib, EntryPoint = "gtk_action_get_label")]
    internal static partial nint ActionGetLabel(nint action);

    [LibraryImport(Lib, EntryPoint = "gtk_action_get_sensitive")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool ActionGetSensitive(nint action);

    [LibraryImport(GdkLib, EntryPoint = "gdk_error_trap_push")]
    internal static partial void GdkErrorTrapPush();

    [LibraryImport(GdkLib, EntryPoint = "gdk_offscreen_window_get_surface")]
    internal static partial nint GdkOffscreenWindowGetSurface(nint window);

    [LibraryImport(GdkLib, EntryPoint = "gdk_event_new")]
    internal static partial nint GdkEventNew(int type);

    [LibraryImport(GdkLib, EntryPoint = "gdk_event_free")]
    internal static partial void GdkEventFree(nint gdkEvent);

    [LibraryImport(GdkLib, EntryPoint = "gdk_event_set_device")]
    internal static partial void GdkEventSetDevice(nint gdkEvent, nint device);

    [LibraryImport(GdkLib, EntryPoint = "gdk_event_set_source_device")]
    internal static partial void GdkEventSetSourceDevice(nint gdkEvent, nint device);

    [LibraryImport(GdkLib, EntryPoint = "gdk_display_get_default")]
    internal static partial nint GdkDisplayGetDefault();

    [LibraryImport(GdkLib, EntryPoint = "gdk_display_get_default_seat")]
    internal static partial nint GdkDisplayGetDefaultSeat(nint display);

    [LibraryImport(GdkLib, EntryPoint = "gdk_seat_get_pointer")]
    internal static partial nint GdkSeatGetPointer(nint seat);

    [LibraryImport(GdkLib, EntryPoint = "gdk_seat_get_keyboard")]
    internal static partial nint GdkSeatGetKeyboard(nint seat);

    [LibraryImport(GdkLib, EntryPoint = "gdk_keymap_get_for_display")]
    internal static partial nint GdkKeymapGetForDisplay(nint display);

    [LibraryImport(GdkLib, EntryPoint = "gdk_keymap_get_entries_for_keyval")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool GdkKeymapGetEntriesForKeyval(nint keymap, uint keyval, nint* keys, int* count);

    [LibraryImport(GdkLib, EntryPoint = "gdk_unicode_to_keyval")]
    internal static partial uint GdkUnicodeToKeyval(uint character);
}

internal static unsafe partial class Cairo
{
    private const string Lib = "libcairo.so.2";

    /// <summary>CAIRO_FORMAT_ARGB32: premultiplied B, G, R, A bytes (little-endian), the layout of Format32bppPArgb.</summary>
    internal const int FormatArgb32 = 0;
    internal const int OperatorSource = 1;

    [LibraryImport(Lib, EntryPoint = "cairo_image_surface_create_for_data")]
    internal static partial nint ImageSurfaceCreateForData(nint data, int format, int width, int height, int stride);

    [LibraryImport(Lib, EntryPoint = "cairo_image_surface_get_width")]
    internal static partial int ImageSurfaceGetWidth(nint surface);

    [LibraryImport(Lib, EntryPoint = "cairo_image_surface_get_height")]
    internal static partial int ImageSurfaceGetHeight(nint surface);

    [LibraryImport(Lib, EntryPoint = "cairo_create")]
    internal static partial nint Create(nint surface);

    [LibraryImport(Lib, EntryPoint = "cairo_destroy")]
    internal static partial void Destroy(nint cr);

    [LibraryImport(Lib, EntryPoint = "cairo_set_operator")]
    internal static partial void SetOperator(nint cr, int op);

    [LibraryImport(Lib, EntryPoint = "cairo_set_source_surface")]
    internal static partial void SetSourceSurface(nint cr, nint surface, double x, double y);

    [LibraryImport(Lib, EntryPoint = "cairo_rectangle")]
    internal static partial void Rectangle(nint cr, double x, double y, double width, double height);

    [LibraryImport(Lib, EntryPoint = "cairo_clip")]
    internal static partial void Clip(nint cr);

    [LibraryImport(Lib, EntryPoint = "cairo_paint")]
    internal static partial void Paint(nint cr);

    [LibraryImport(Lib, EntryPoint = "cairo_surface_flush")]
    internal static partial void SurfaceFlush(nint surface);

    [LibraryImport(Lib, EntryPoint = "cairo_surface_destroy")]
    internal static partial void SurfaceDestroy(nint surface);
}

internal static unsafe partial class WebKitNative
{
    private const string Lib = "libwebkit2gtk-4.1.so.0";

    [LibraryImport(Lib, EntryPoint = "webkit_input_method_context_get_type")]
    internal static partial nuint InputMethodContextGetType();

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_set_input_method_context")]
    internal static partial void SetInputMethodContext(nint webView, nint context);

    internal const int PolicyNavigationAction = 0;
    internal const int PolicyNewWindowAction = 1;
    internal const int PolicyResponse = 2;

    internal const int LoadStarted = 0;
    internal const int LoadRedirected = 1;
    internal const int LoadCommitted = 2;
    internal const int LoadFinished = 3;

    // The values of WebViewScriptDialogKind.
    internal const int ScriptDialogAlert = 0;
    internal const int ScriptDialogPrompt = 2;

    internal const int InjectAllFrames = 0;
    internal const int InjectTopFrame = 1;
    internal const int InjectAtDocumentStart = 0;

    [LibraryImport(Lib, EntryPoint = "webkit_get_major_version")]
    internal static partial uint GetMajorVersion();

    [LibraryImport(Lib, EntryPoint = "webkit_get_minor_version")]
    internal static partial uint GetMinorVersion();

    [LibraryImport(Lib, EntryPoint = "webkit_get_micro_version")]
    internal static partial uint GetMicroVersion();

    [LibraryImport(Lib, EntryPoint = "webkit_web_context_new")]
    internal static partial nint WebContextNew();

    [LibraryImport(Lib, EntryPoint = "webkit_web_context_set_sandbox_enabled")]
    internal static partial void WebContextSetSandboxEnabled(nint context, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_new_with_context")]
    internal static partial nint WebViewNew(nint context);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_download_uri", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint DownloadUri(nint view, string uri);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_execute_editing_command", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void ExecuteEditingCommand(nint view, string command);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_load_uri", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void LoadUri(nint view, string uri);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_load_html", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void LoadHtml(nint view, string content, string? baseUri);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_load_bytes", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void LoadBytes(nint view, nint bytes, string? mimeType, string? encoding, string? baseUri);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_load_request")]
    internal static partial void LoadRequest(nint view, nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_uri_request_new", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint UriRequestNew(string uri);

    /// <summary>The SoupMessageHeaders of a request (NULL for URIs that are not HTTP), owned by the request.</summary>
    [LibraryImport(Lib, EntryPoint = "webkit_uri_request_get_http_headers")]
    internal static partial nint UriRequestGetHttpHeaders(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_context")]
    internal static partial nint GetContext(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_context_get_cookie_manager")]
    internal static partial nint WebContextGetCookieManager(nint context);

    [LibraryImport(Lib, EntryPoint = "webkit_cookie_manager_get_cookies", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void CookieManagerGetCookies(nint manager, string uri, nint cancellable, nint callback, nint userData);

    /// <summary>Returns a GList of SoupCookie* (the caller frees the cookies and the list).</summary>
    [LibraryImport(Lib, EntryPoint = "webkit_cookie_manager_get_cookies_finish")]
    internal static partial nint CookieManagerGetCookiesFinish(nint manager, nint result, nint* error);

    [LibraryImport(Lib, EntryPoint = "webkit_cookie_manager_add_cookie")]
    internal static partial void CookieManagerAddCookie(nint manager, nint cookie, nint cancellable, nint callback, nint userData);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_can_go_back")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool CanGoBack(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_can_go_forward")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool CanGoForward(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_go_back")]
    internal static partial void GoBack(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_go_forward")]
    internal static partial void GoForward(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_reload")]
    internal static partial void Reload(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_stop_loading")]
    internal static partial void StopLoading(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_main_resource")]
    internal static partial nint GetMainResource(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_resource_get_response")]
    internal static partial nint WebResourceGetResponse(nint resource);

    [LibraryImport(Lib, EntryPoint = "webkit_uri_response_get_status_code")]
    internal static partial uint UriResponseGetStatusCode(nint response);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_uri")]
    internal static partial nint GetUri(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_title")]
    internal static partial nint GetTitle(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_is_loading")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool IsLoading(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_estimated_load_progress")]
    internal static partial double GetEstimatedLoadProgress(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_set_zoom_level")]
    internal static partial void SetZoomLevel(nint view, double level);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_settings")]
    internal static partial nint GetSettings(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_user_agent", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void SettingsSetUserAgent(nint settings, string? userAgent);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_get_user_agent")]
    internal static partial nint SettingsGetUserAgent(nint settings);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_enable_developer_extras")]
    internal static partial void SettingsSetEnableDeveloperExtras(nint settings, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_enable_media_stream")]
    internal static partial void SettingsSetEnableMediaStream(nint settings, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_permission_request_allow")]
    internal static partial void PermissionRequestAllow(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_permission_request_deny")]
    internal static partial void PermissionRequestDeny(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_user_media_permission_is_for_audio_device")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool UserMediaIsForAudio(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_user_media_permission_is_for_video_device")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool UserMediaIsForVideo(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_get_enable_developer_extras")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool SettingsGetEnableDeveloperExtras(nint settings);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_inspector")]
    internal static partial nint GetInspector(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_inspector_show")]
    internal static partial void InspectorShow(nint inspector);

    [LibraryImport(Lib, EntryPoint = "webkit_web_inspector_detach")]
    internal static partial void InspectorDetach(nint inspector);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_enable_write_console_messages_to_stdout")]
    internal static partial void SettingsSetWriteConsoleMessagesToStdout(nint settings, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_user_content_manager")]
    internal static partial nint GetUserContentManager(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_user_content_manager_register_script_message_handler", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool RegisterScriptMessageHandler(nint manager, string name);

    /// <summary>The JSCValue of the WebKitJavascriptResult of "script-message-received", owned by the result.</summary>
    [LibraryImport(Lib, EntryPoint = "webkit_javascript_result_get_js_value")]
    internal static partial nint JavascriptResultGetJsValue(nint result);

    [LibraryImport(Lib, EntryPoint = "webkit_user_content_manager_add_script")]
    internal static partial void AddScript(nint manager, nint script);

    [LibraryImport(Lib, EntryPoint = "webkit_user_content_manager_remove_script")]
    internal static partial void RemoveScript(nint manager, nint script);

    [LibraryImport(Lib, EntryPoint = "webkit_user_script_new", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint UserScriptNew(string source, int injectedFrames, int injectionTime, nint allowList, nint blockList);

    [LibraryImport(Lib, EntryPoint = "webkit_user_script_unref")]
    internal static partial void UserScriptUnref(nint script);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_evaluate_javascript", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void EvaluateJavascript(nint view, string script, nint length, string? worldName, string? sourceUri, nint cancellable, nint callback, nint userData);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_evaluate_javascript_finish")]
    internal static partial nint EvaluateJavascriptFinish(nint view, nint result, nint* error);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_snapshot")]
    internal static partial void GetSnapshot(nint view, int region, int options, nint cancellable, nint callback, nint userData);

    /// <summary>Returns a cairo_surface_t* (the caller destroys it).</summary>
    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_snapshot_finish")]
    internal static partial nint GetSnapshotFinish(nint view, nint result, nint* error);

    [LibraryImport(Lib, EntryPoint = "webkit_navigation_policy_decision_get_navigation_action")]
    internal static partial nint NavigationPolicyDecisionGetNavigationAction(nint decision);

    [LibraryImport(Lib, EntryPoint = "webkit_navigation_action_get_request")]
    internal static partial nint NavigationActionGetRequest(nint action);

    [LibraryImport(Lib, EntryPoint = "webkit_navigation_action_is_user_gesture")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool NavigationActionIsUserGesture(nint action);

    [LibraryImport(Lib, EntryPoint = "webkit_navigation_action_is_redirect")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool NavigationActionIsRedirect(nint action);

    [LibraryImport(Lib, EntryPoint = "webkit_navigation_action_get_frame_name")]
    internal static partial nint NavigationActionGetFrameName(nint action);

    [LibraryImport(Lib, EntryPoint = "webkit_uri_request_get_uri")]
    internal static partial nint UriRequestGetUri(nint request);

    [LibraryImport(Lib, EntryPoint = "webkit_response_policy_decision_is_mime_type_supported")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool ResponsePolicyDecisionIsMimeTypeSupported(nint decision);

    [LibraryImport(Lib, EntryPoint = "webkit_response_policy_decision_get_request")]
    internal static partial nint ResponsePolicyDecisionGetRequest(nint decision);

    [LibraryImport(Lib, EntryPoint = "webkit_policy_decision_ignore")]
    internal static partial void PolicyDecisionIgnore(nint decision);

    [LibraryImport(Lib, EntryPoint = "webkit_policy_decision_download")]
    internal static partial void PolicyDecisionDownload(nint decision);

    [LibraryImport(Lib, EntryPoint = "webkit_hit_test_result_get_link_uri")]
    internal static partial nint HitTestResultGetLinkUri(nint result);

    [LibraryImport(Lib, EntryPoint = "webkit_hit_test_result_get_image_uri")]
    internal static partial nint HitTestResultGetImageUri(nint result);

    [LibraryImport(Lib, EntryPoint = "webkit_hit_test_result_context_is_link")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool HitTestResultIsLink(nint result);

    [LibraryImport(Lib, EntryPoint = "webkit_hit_test_result_context_is_editable")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool HitTestResultIsEditable(nint result);

    [LibraryImport(Lib, EntryPoint = "webkit_context_menu_get_items")]
    internal static partial nint ContextMenuGetItems(nint menu);

    [LibraryImport(Lib, EntryPoint = "webkit_context_menu_item_is_separator")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool ContextMenuItemIsSeparator(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_context_menu_item_get_stock_action")]
    internal static partial int ContextMenuItemGetStockAction(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_context_menu_item_get_action")]
    internal static partial nint ContextMenuItemGetAction(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_get_n_items")]
    internal static partial uint OptionMenuGetItemCount(nint menu);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_get_item")]
    internal static partial nint OptionMenuGetItem(nint menu, uint index);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_item_get_label")]
    internal static partial nint OptionMenuItemGetLabel(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_item_is_enabled")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool OptionMenuItemIsEnabled(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_item_is_selected")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool OptionMenuItemIsSelected(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_item_is_group_label")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool OptionMenuItemIsGroupLabel(nint item);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_activate_item")]
    internal static partial void OptionMenuActivateItem(nint menu, uint index);

    [LibraryImport(Lib, EntryPoint = "webkit_option_menu_close")]
    internal static partial void OptionMenuClose(nint menu);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_ref")]
    internal static partial nint ScriptDialogRef(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_unref")]
    internal static partial void ScriptDialogUnref(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_close")]
    internal static partial void ScriptDialogClose(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_confirm_set_confirmed")]
    internal static partial void ScriptDialogConfirmSetConfirmed(nint dialog, [MarshalAs(UnmanagedType.I4)] bool confirmed);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_get_dialog_type")]
    internal static partial int ScriptDialogGetDialogType(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_get_message")]
    internal static partial nint ScriptDialogGetMessage(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_prompt_get_default_text")]
    internal static partial nint ScriptDialogPromptGetDefaultText(nint dialog);

    [LibraryImport(Lib, EntryPoint = "webkit_script_dialog_prompt_set_text", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void ScriptDialogPromptSetText(nint dialog, string text);
}

internal static unsafe partial class Soup
{
    private const string Lib = "libsoup-3.0.so.0";

    [LibraryImport(Lib, EntryPoint = "soup_session_new")]
    internal static partial nint SessionNew();

    [LibraryImport(Lib, EntryPoint = "soup_session_set_user_agent", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void SessionSetUserAgent(nint session, string? userAgent);

    [LibraryImport(Lib, EntryPoint = "soup_session_add_feature")]
    internal static partial void SessionAddFeature(nint session, nint feature);

    [LibraryImport(Lib, EntryPoint = "soup_session_send_and_read_async")]
    internal static partial void SessionSendAndReadAsync(nint session, nint message, int priority, nint cancellable, nint callback, nint userData);

    [LibraryImport(Lib, EntryPoint = "soup_session_send_and_read_finish")]
    internal static partial nint SessionSendAndReadFinish(nint session, nint result, nint* error);

    [LibraryImport(Lib, EntryPoint = "soup_message_new", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint MessageNew(string method, string uri);

    [LibraryImport(Lib, EntryPoint = "soup_message_get_request_headers")]
    internal static partial nint MessageGetRequestHeaders(nint message);

    [LibraryImport(Lib, EntryPoint = "soup_message_get_response_headers")]
    internal static partial nint MessageGetResponseHeaders(nint message);

    [LibraryImport(Lib, EntryPoint = "soup_message_set_request_body_from_bytes", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MessageSetRequestBodyFromBytes(nint message, string? contentType, nint bytes);

    [LibraryImport(Lib, EntryPoint = "soup_message_get_status")]
    internal static partial uint MessageGetStatus(nint message);

    [LibraryImport(Lib, EntryPoint = "soup_message_get_uri")]
    internal static partial nint MessageGetUri(nint message);

    [LibraryImport(Lib, EntryPoint = "soup_message_headers_append", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MessageHeadersAppend(nint headers, string name, string value);

    [LibraryImport(Lib, EntryPoint = "soup_message_headers_replace", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MessageHeadersReplace(nint headers, string name, string value);

    [LibraryImport(Lib, EntryPoint = "soup_message_headers_get_one", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial nint MessageHeadersGetOne(nint headers, string name);

    [LibraryImport(Lib, EntryPoint = "soup_cookie_jar_new")]
    internal static partial nint CookieJarNew();

    /// <summary>Takes ownership of the cookie.</summary>
    [LibraryImport(Lib, EntryPoint = "soup_cookie_jar_add_cookie")]
    internal static partial void CookieJarAddCookie(nint jar, nint cookie);

    /// <summary>A GSList of copies of the cookies of the jar (the caller frees them and the list).</summary>
    [LibraryImport(Lib, EntryPoint = "soup_cookie_jar_all_cookies")]
    internal static partial nint CookieJarAllCookies(nint jar);

    [LibraryImport(Lib, EntryPoint = "soup_cookie_copy")]
    internal static partial nint CookieCopy(nint cookie);

    [LibraryImport(Lib, EntryPoint = "soup_cookie_free")]
    internal static partial void CookieFree(nint cookie);
}

internal static unsafe partial class Jsc
{
    private const string Lib = "libjavascriptcoregtk-4.1.so.0";

    [LibraryImport(Lib, EntryPoint = "jsc_value_to_json")]
    internal static partial nint ValueToJson(nint value, uint indent);

    [LibraryImport(Lib, EntryPoint = "jsc_value_to_string")]
    internal static partial nint ValueToString(nint value);

    [LibraryImport(Lib, EntryPoint = "jsc_value_is_undefined")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool ValueIsUndefined(nint value);
}
