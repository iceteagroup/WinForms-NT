// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Windows.Forms.Devices;
using Wire = System.Windows.Forms.Platform.Linux.DBus;

namespace System.Windows.Forms.Platform.Linux.Session;

/// <summary>
///  The system's Open, Save and folder dialogs of the Linux backends (X11, Wayland, SDL on Linux) for
///  <see cref="NativeUI.Dialogs"/>: the desktop's own file chooser (GNOME, KDE, the GTK one elsewhere) through the XDG
///  desktop portal (<c>org.freedesktop.portal.FileChooser</c> on the session bus), also for sandboxed (Flatpak, Snap)
///  applications. Ported from WPF-NT's <c>PortalDialogs</c>.
/// </summary>
/// <remarks>
///  The portal answers with a <c>Response</c> signal on a request object; the dialog's task completes on the UI thread
///  (the modal loop of <see cref="CommonDialog"/> keeps the application painting meanwhile). Without a session bus or a
///  portal with a file chooser (a folder picker needs version 3), the task completes with null and WinForms-NT's dialog
///  is shown.
/// </remarks>
internal sealed class PortalFileDialogs
{
    private const string PortalName = "org.freedesktop.portal.Desktop";
    private const string PortalPath = "/org/freedesktop/portal/desktop";
    private const string FileChooser = "org.freedesktop.portal.FileChooser";
    private const string RequestInterface = "org.freedesktop.portal.Request";

    private static int s_token;

    private readonly SemaphoreSlim _connectLock = new(1, 1);
    private readonly Func<IPlatformWindow?, string> _parentWindow;
    private Wire.DBusConnection? _bus;
    private uint _version;
    private bool _unavailable;
    private Action<Wire.DBusMessage>? _signals;

    /// <param name="parentWindow">
    ///  The portal's <c>parent_window</c> of an owner (<c>x11:</c> and the window id in hexadecimal), or an empty string.
    /// </param>
    public PortalFileDialogs(Func<IPlatformWindow?, string> parentWindow) => _parentWindow = parentWindow;

    /// <summary>The <c>parent_window</c> of an X11 window id: <c>x11:</c> and the id in hexadecimal; empty for 0.</summary>
    public static string X11Parent(nint window) => window == 0 ? string.Empty : "x11:" + ((ulong)window).ToString("x", CultureInfo.InvariantCulture);

    /// <summary>Shows the chooser; completes on the UI thread with the names (none: cancelled) or null (no portal).</summary>
    public Task<PlatformSystemFileResult?> ShowAsync(IPlatformWindow? owner, PlatformSystemFileRequest request)
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsFreeBSD())
        {
            return Task.FromResult<PlatformSystemFileResult?>(null);
        }

        string parent = _parentWindow(owner);
        return NTDeviceTasks.OnUIThread(Task.Run(() => ShowCoreAsync(parent, request)), null);
    }

    private async Task<PlatformSystemFileResult?> ShowCoreAsync(string parent, PlatformSystemFileRequest request)
    {
        Wire.DBusConnection? bus = await ConnectAsync().ConfigureAwait(false);
        if (bus is null || (request.Kind == PlatformSystemDialogKind.Folder && _version < 3))
        {
            return null;
        }

        string token = "winformsnt" + Interlocked.Increment(ref s_token).ToString(CultureInfo.InvariantCulture);
        string sender = bus.UniqueName.TrimStart(':').Replace('.', '_');
        string requestPath = $"{PortalPath}/request/{sender}/{token}";
        TaskCompletionSource<Wire.DBusMessage?> response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string expectedPath = requestPath;
        void OnSignal(Wire.DBusMessage signal)
        {
            if (signal.Member == "Response" && signal.Interface == RequestInterface && signal.Path == Volatile.Read(ref expectedPath))
            {
                response.TrySetResult(signal);
            }
        }

        void OnClosed() => response.TrySetResult(null);

        _signals += OnSignal;
        bus.Closed += OnClosed;
        try
        {
            bus.AddMatch(MatchRule(requestPath));
            Wire.DBusWriter body = new();
            body.WriteString(parent);
            body.WriteString(request.Title ?? string.Empty);
            WriteOptions(body, request, token);
            Wire.DBusMessage reply = await bus.CallAsync(Wire.DBusMessage.MethodCall(
                PortalName, PortalPath, FileChooser, request.Kind == PlatformSystemDialogKind.Save ? "SaveFile" : "OpenFile", "ssa{sv}", body)).ConfigureAwait(false);
            if (reply.Type == Wire.DBusMessageType.Error)
            {
                // The portal failed (no file chooser backend for this desktop): WinForms-NT's dialog.
                DBusSession.Trace($"portal {FileChooser}: {reply.ErrorText()}");
                return null;
            }

            // Portals older than version 0.9 ignore the handle token: the request is the path returned.
            if (reply.BodyReader().ReadObjectPath() is { } handle && handle != requestPath)
            {
                Volatile.Write(ref expectedPath, handle);
                bus.AddMatch(MatchRule(handle));
            }

            return await response.Task.ConfigureAwait(false) is { } answer ? ToResult(request, answer) : null;
        }
        catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException)
        {
            DBusSession.Trace($"portal {FileChooser}: {ex.Message}");
            return null;
        }
        finally
        {
            _signals -= OnSignal;
            bus.Closed -= OnClosed;
        }
    }

    private static string MatchRule(string path) => $"type='signal',interface='{RequestInterface}',member='Response',path='{path}'";

    /// <summary>The portal's options of a request (<c>a{sv}</c>).</summary>
    internal static void WriteOptions(Wire.DBusWriter body, PlatformSystemFileRequest request, string token)
    {
        Wire.DBusWriter.ArrayStart options = body.BeginArray(8);
        Entry(body, "handle_token", w => w.WriteVariantString(token));
        Entry(body, "modal", w => w.WriteVariantBoolean(true));
        if (request.Kind != PlatformSystemDialogKind.Save)
        {
            Entry(body, "multiple", w => w.WriteVariantBoolean(request.Multiselect));
        }

        IReadOnlyList<(string Name, string[] Patterns)> filters = request.Filters;
        if (request.Kind == PlatformSystemDialogKind.Folder)
        {
            Entry(body, "directory", w => w.WriteVariantBoolean(true));
        }
        else if (filters.Count > 0)
        {
            Entry(body, "filters", w => w.WriteVariant("a(sa(us))", w =>
            {
                Wire.DBusWriter.ArrayStart array = w.BeginArray(8);
                foreach ((string name, string[] patterns) in filters)
                {
                    WriteFilter(w, name, patterns);
                }

                w.EndArray(array);
            }));

            (string Name, string[] Patterns) current = filters[Math.Clamp(request.FilterIndex, 1, filters.Count) - 1];
            Entry(body, "current_filter", w => w.WriteVariant("(sa(us))", w => WriteFilter(w, current.Name, current.Patterns)));
        }

        string folder = request.StartDirectory;
        if (folder.Length > 0 && Directory.Exists(folder))
        {
            Entry(body, "current_folder", w => w.WriteVariant("ay", w => WriteBytes(w, Path.GetFullPath(folder))));
        }

        if (request.Kind == PlatformSystemDialogKind.Save)
        {
            if (request.ProposedName is { Length: > 0 } name)
            {
                Entry(body, "current_name", w => w.WriteVariantString(name));
            }

            if (request.FileName is { } file && Path.IsPathFullyQualified(file) && File.Exists(file))
            {
                Entry(body, "current_file", w => w.WriteVariant("ay", w => WriteBytes(w, file)));
            }
        }

        body.EndArray(options);

        static void Entry(Wire.DBusWriter w, string key, Action<Wire.DBusWriter> value)
        {
            w.BeginStruct();
            w.WriteString(key);
            value(w);
        }
    }

    /// <summary>A filter as the portal's <c>(sa(us))</c>: glob patterns, made case-insensitive (<c>*.[tT][xX][tT]</c>).</summary>
    private static void WriteFilter(Wire.DBusWriter w, string name, string[] patterns)
    {
        w.BeginStruct();
        w.WriteString(name);
        Wire.DBusWriter.ArrayStart array = w.BeginArray(8);
        bool any = false;
        foreach (string pattern in patterns)
        {
            w.BeginStruct();
            w.WriteUInt32(0);
            w.WriteString(pattern is "*.*" or "*" ? "*" : CaseInsensitiveGlob(pattern));
            any = true;
        }

        if (!any)
        {
            w.BeginStruct();
            w.WriteUInt32(0);
            w.WriteString("*");
        }

        w.EndArray(array);
    }

    /// <summary>A path as the portal's null-terminated byte array (<c>ay</c>).</summary>
    private static void WriteBytes(Wire.DBusWriter w, string path)
    {
        Wire.DBusWriter.ArrayStart array = w.BeginArray(1);
        foreach (byte b in Encoding.UTF8.GetBytes(path))
        {
            w.WriteByte(b);
        }

        w.WriteByte(0);
        w.EndArray(array);
    }

    /// <summary>Makes a glob pattern match letters of either case (GTK's patterns are case-sensitive).</summary>
    internal static string CaseInsensitiveGlob(string pattern)
    {
        StringBuilder builder = new(pattern.Length * 4);
        foreach (char c in pattern)
        {
            char lower = char.ToLowerInvariant(c), upper = char.ToUpperInvariant(c);
            if (lower != upper)
            {
                builder.Append('[').Append(lower).Append(upper).Append(']');
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>Turns the portal's <c>Response</c> (<c>u response, a{sv} results</c>) into a result.</summary>
    internal static PlatformSystemFileResult ToResult(PlatformSystemFileRequest request, Wire.DBusMessage answer)
    {
        Wire.DBusReader reader = answer.BodyReader();
        if (reader.ReadUInt32() != 0)
        {
            return new PlatformSystemFileResult([], request.FilterIndex);
        }

        List<string> paths = [];
        int filterIndex = request.FilterIndex;
        if (reader.ReadValue("a{sv}") is List<object?> results)
        {
            foreach (object? item in results)
            {
                if (item is not object?[] { Length: 2 } entry || entry[0] is not string key)
                {
                    continue;
                }

                if (key == "uris" && entry[1] is List<object?> uris)
                {
                    foreach (object? value in uris)
                    {
                        if (value is string uri && Uri.TryCreate(uri, UriKind.Absolute, out Uri? parsed) && parsed.IsFile)
                        {
                            paths.Add(parsed.LocalPath);
                        }
                    }
                }
                else if (key == "current_filter" && entry[1] is object?[] { Length: > 0 } chosen && chosen[0] is string name)
                {
                    IReadOnlyList<(string Name, string[] Patterns)> filters = request.Filters;
                    for (int i = 0; i < filters.Count; i++)
                    {
                        if (filters[i].Name == name)
                        {
                            filterIndex = i + 1;
                            break;
                        }
                    }
                }
            }
        }

        return new PlatformSystemFileResult([.. paths], filterIndex);
    }

    /// <summary>Connects to the session bus and checks that a portal offers the file chooser; null when not.</summary>
    private async Task<Wire.DBusConnection?> ConnectAsync()
    {
        await _connectLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_bus is { IsConnected: true })
            {
                return _bus;
            }

            if (_unavailable || Wire.DBusConnection.SessionBusAddress() is not { } address)
            {
                return null;
            }

            Wire.DBusConnection bus;
            try
            {
                bus = Wire.DBusConnection.Connect(address, TimeSpan.FromSeconds(5));
            }
            catch (IOException ex)
            {
                DBusSession.Trace($"portal: {ex.Message}");
                return null;
            }

            bus.SignalHandler = message => _signals?.Invoke(message);
            try
            {
                // The portal is started by D-Bus activation on the first call: give it time.
                Wire.DBusWriter body = new();
                body.WriteString(FileChooser);
                body.WriteString("version");
                Task<Wire.DBusMessage> call = bus.CallAsync(Wire.DBusMessage.MethodCall(PortalName, PortalPath, "org.freedesktop.DBus.Properties", "Get", "ss", body));
                if (await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(25))).ConfigureAwait(false) != call
                    || call.Result is not { Type: Wire.DBusMessageType.MethodReturn } version)
                {
                    throw new InvalidOperationException("No desktop portal with a file chooser.");
                }

                _version = version.BodyReader().ReadVariant() is uint number ? number : 1;
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or IOException)
            {
                // No portal, or none with a file chooser: remembered for the process.
                DBusSession.Trace($"portal: {ex.Message}");
                _unavailable = true;
                bus.Dispose();
                return null;
            }

            _bus = bus;
            return bus;
        }
        finally
        {
            _connectLock.Release();
        }
    }
}
