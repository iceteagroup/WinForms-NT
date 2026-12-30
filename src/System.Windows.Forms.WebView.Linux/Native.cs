// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Runtime.InteropServices;

namespace System.Windows.Forms.Platform.WebKit;

// The native API used by the WebKitGTK host. Only what WebKitGtkWebView needs, from:
//   libglib-2.0 / libgobject-2.0  main loop, signals, memory
//   libgtk-4                      the toplevel window that holds the web view (X11 backend), key events
//   libwebkitgtk-6.0              WebKitWebView and friends (WebKitGTK 2.40+ API for GTK 4)
//   libjavascriptcoregtk-6.0      JSCValue results of scripts and script messages
//   libsoup-3.0                   POST requests of WebBrowser.Navigate (WebKitPost)
//   libX11 / libXext              reparenting under the SDL window, placement, shape (clip), input focus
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

    [LibraryImport(Lib, EntryPoint = "g_free")]
    internal static partial void Free(nint memory);

    /// <summary><c>g_idle_add</c>: <paramref name="function"/> (<c>gboolean (*)(gpointer)</c>) runs on the next turn of the GLib loop.</summary>
    [LibraryImport(Lib, EntryPoint = "g_idle_add")]
    internal static partial uint IdleAdd(nint function, nint data);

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

    [LibraryImport(Lib, EntryPoint = "g_signal_handlers_disconnect_matched")]
    internal static partial uint SignalHandlersDisconnectMatched(nint instance, int mask, uint signalId, uint detail, nint closure, nint func, nint data);

    [LibraryImport(Lib, EntryPoint = "g_object_ref")]
    internal static partial nint Ref(nint obj);

    [LibraryImport(Lib, EntryPoint = "g_object_unref")]
    internal static partial void Unref(nint obj);

    /// <summary>G_SIGNAL_MATCH_DATA: disconnects every handler connected with a given user data.</summary>
    internal const int SignalMatchData = 1 << 4;

    internal static void Connect(nint instance, string signal, nint handler, nint data) => SignalConnectData(instance, signal, handler, data, 0, 0);
}

internal static unsafe partial class Gtk
{
    private const string Lib = "libgtk-4.so.1";

    internal const int PhaseCapture = 1;
    internal const uint ShiftMask = 1 << 0;
    internal const uint ControlMask = 1 << 2;
    internal const uint AltMask = 1 << 3;

    [LibraryImport(Lib, EntryPoint = "gdk_set_allowed_backends", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void GdkSetAllowedBackends(string backends);

    [LibraryImport(Lib, EntryPoint = "gtk_init_check")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool InitCheck();

    [LibraryImport(Lib, EntryPoint = "gtk_window_new")]
    internal static partial nint WindowNew();

    [LibraryImport(Lib, EntryPoint = "gtk_window_set_decorated")]
    internal static partial void WindowSetDecorated(nint window, [MarshalAs(UnmanagedType.I4)] bool setting);

    [LibraryImport(Lib, EntryPoint = "gtk_window_set_child")]
    internal static partial void WindowSetChild(nint window, nint child);

    [LibraryImport(Lib, EntryPoint = "gtk_window_set_default_size")]
    internal static partial void WindowSetDefaultSize(nint window, int width, int height);

    [LibraryImport(Lib, EntryPoint = "gtk_window_destroy")]
    internal static partial void WindowDestroy(nint window);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_realize")]
    internal static partial void WidgetRealize(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_set_visible")]
    internal static partial void WidgetSetVisible(nint widget, [MarshalAs(UnmanagedType.I4)] bool visible);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_grab_focus")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool WidgetGrabFocus(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_has_focus")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool WidgetHasFocus(nint widget);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_set_size_request")]
    internal static partial void WidgetSetSizeRequest(nint widget, int width, int height);

    [LibraryImport(Lib, EntryPoint = "gtk_widget_add_controller")]
    internal static partial void WidgetAddController(nint widget, nint controller);

    [LibraryImport(Lib, EntryPoint = "gtk_event_controller_key_new")]
    internal static partial nint EventControllerKeyNew();

    [LibraryImport(Lib, EntryPoint = "gtk_event_controller_set_propagation_phase")]
    internal static partial void EventControllerSetPropagationPhase(nint controller, int phase);

    [LibraryImport(Lib, EntryPoint = "gtk_native_get_surface")]
    internal static partial nint NativeGetSurface(nint native);

    [LibraryImport(Lib, EntryPoint = "gdk_display_get_default")]
    internal static partial nint GdkDisplayGetDefault();

    [LibraryImport(Lib, EntryPoint = "gdk_x11_display_get_xdisplay")]
    internal static partial nint GdkX11DisplayGetXDisplay(nint display);

    [LibraryImport(Lib, EntryPoint = "gdk_x11_surface_get_xid")]
    internal static partial nuint GdkX11SurfaceGetXid(nint surface);

    [LibraryImport(Lib, EntryPoint = "gdk_texture_get_width")]
    internal static partial int GdkTextureGetWidth(nint texture);

    [LibraryImport(Lib, EntryPoint = "gdk_texture_get_height")]
    internal static partial int GdkTextureGetHeight(nint texture);

    /// <summary>Copies the texture as GDK_MEMORY_DEFAULT (B8G8R8A8 premultiplied on little-endian).</summary>
    [LibraryImport(Lib, EntryPoint = "gdk_texture_download")]
    internal static partial void GdkTextureDownload(nint texture, byte* data, nuint stride);
}

internal static unsafe partial class WebKitNative
{
    private const string Lib = "libwebkitgtk-6.0.so.4";

    internal const int PolicyNavigationAction = 0;
    internal const int PolicyNewWindowAction = 1;
    internal const int PolicyResponse = 2;

    internal const int LoadStarted = 0;
    internal const int LoadRedirected = 1;
    internal const int LoadCommitted = 2;
    internal const int LoadFinished = 3;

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

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_new")]
    internal static partial nint WebViewNew();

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

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_network_session")]
    internal static partial nint GetNetworkSession(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_network_session_get_cookie_manager")]
    internal static partial nint NetworkSessionGetCookieManager(nint session);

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

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_zoom_level")]
    internal static partial double GetZoomLevel(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_settings")]
    internal static partial nint GetSettings(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_user_agent", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void SettingsSetUserAgent(nint settings, string? userAgent);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_get_user_agent")]
    internal static partial nint SettingsGetUserAgent(nint settings);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_enable_developer_extras")]
    internal static partial void SettingsSetEnableDeveloperExtras(nint settings, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_get_enable_developer_extras")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool SettingsGetEnableDeveloperExtras(nint settings);

    // The Web Inspector: WebKitGTK only (WPE WebKit has remote inspection only, no inspector window).
    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_inspector")]
    internal static partial nint GetInspector(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_web_inspector_show")]
    internal static partial void InspectorShow(nint inspector);

    [LibraryImport(Lib, EntryPoint = "webkit_web_inspector_is_attached")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool InspectorIsAttached(nint inspector);

    [LibraryImport(Lib, EntryPoint = "webkit_web_inspector_detach")]
    internal static partial void InspectorDetach(nint inspector);

    [LibraryImport(Lib, EntryPoint = "webkit_settings_set_enable_write_console_messages_to_stdout")]
    internal static partial void SettingsSetWriteConsoleMessagesToStdout(nint settings, [MarshalAs(UnmanagedType.I4)] bool enabled);

    [LibraryImport(Lib, EntryPoint = "webkit_web_view_get_user_content_manager")]
    internal static partial nint GetUserContentManager(nint view);

    [LibraryImport(Lib, EntryPoint = "webkit_user_content_manager_register_script_message_handler", StringMarshalling = StringMarshalling.Utf8)]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool RegisterScriptMessageHandler(nint manager, string name, string? worldName);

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
    private const string Lib = "libjavascriptcoregtk-6.0.so.1";

    [LibraryImport(Lib, EntryPoint = "jsc_value_to_json")]
    internal static partial nint ValueToJson(nint value, uint indent);

    [LibraryImport(Lib, EntryPoint = "jsc_value_to_string")]
    internal static partial nint ValueToString(nint value);

    [LibraryImport(Lib, EntryPoint = "jsc_value_is_undefined")]
    [return: MarshalAs(UnmanagedType.I4)]
    internal static partial bool ValueIsUndefined(nint value);
}

internal static unsafe partial class X11
{
    private const string Lib = "libX11.so.6";
    private const string ExtLib = "libXext.so.6";

    internal const int ShapeBounding = 0;
    internal const int ShapeInput = 2;
    internal const int ShapeSet = 0;
    internal const int RevertToParent = 2;

    [StructLayout(LayoutKind.Sequential)]
    internal struct XRectangle
    {
        public short X;
        public short Y;
        public ushort Width;
        public ushort Height;
    }

    [LibraryImport(Lib, EntryPoint = "XReparentWindow")]
    internal static partial int ReparentWindow(nint display, nuint window, nuint parent, int x, int y);

    [LibraryImport(Lib, EntryPoint = "XMoveResizeWindow")]
    internal static partial int MoveResizeWindow(nint display, nuint window, int x, int y, uint width, uint height);

    [LibraryImport(Lib, EntryPoint = "XMapWindow")]
    internal static partial int MapWindow(nint display, nuint window);

    [LibraryImport(Lib, EntryPoint = "XSetInputFocus")]
    internal static partial int SetInputFocus(nint display, nuint window, int revertTo, nuint time);

    [LibraryImport(Lib, EntryPoint = "XFlush")]
    internal static partial int Flush(nint display);

    [LibraryImport(ExtLib, EntryPoint = "XShapeCombineRectangles")]
    internal static partial void ShapeCombineRectangles(nint display, nuint window, int destKind, int xOffset, int yOffset, XRectangle* rectangles, int count, int op, int ordering);

    [LibraryImport(ExtLib, EntryPoint = "XShapeCombineMask")]
    internal static partial void ShapeCombineMask(nint display, nuint window, int destKind, int xOffset, int yOffset, nuint pixmap, int op);
}
