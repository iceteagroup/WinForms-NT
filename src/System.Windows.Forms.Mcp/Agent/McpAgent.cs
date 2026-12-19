// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.IO.Pipes;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The MCP agent inside an application (docs/MCP.md): registers the application in the per-user directory, serves
///  requests on a pipe (desktop) or over the loopback bridge (browser, Android, iOS), and runs them on the UI thread
///  with <see cref="McpTools"/>.
/// </summary>
internal static class McpAgent
{
    private const string FeatureSwitch = "System.Windows.Forms.Mcp.IsSupported";

    /// <summary>
    ///  The agent registers itself with System.Windows.Forms (<see cref="McpHost"/>) as soon as it is used: by
    ///  Application.EnableMcp, or loaded by name by System.Windows.Forms for WINFORMS_NT_MCP and the runner's options.
    /// </summary>
    static McpAgent()
    {
        McpHost.PlatformReady = OnPlatformReady;
        McpHost.ManagedDialogs = () => UsesManagedDialogs;
    }

    private static readonly object s_lock = new();
    private static bool s_enabled;
    private static bool s_started;
    private static string? s_requestedName;
    private static int s_connections;
    private static readonly List<PosixSignalRegistration> s_signals = [];

    /// <summary>Whether the agent is part of the application (false: trimmed away, WINFORMS_NT_MCP ignored).</summary>
    [FeatureSwitchDefinition(FeatureSwitch)]
    internal static bool IsSupported => !AppContext.TryGetSwitch(FeatureSwitch, out bool supported) || supported;

    internal static bool IsRunning => s_started;

    /// <summary>
    ///  Whether the file dialogs show the managed dialog instead of the system picker (Android, iOS, the browser): an
    ///  agent can work the managed one. <see cref="NativeUI.McpNativeDialogs"/> keeps the system picker.
    /// </summary>
    internal static bool UsesManagedDialogs
        => s_started && !NativeUI.McpNativeDialogs;

    internal static string Id { get; private set; } = "";

    internal static string Name { get; private set; } = "";

    internal static string PipeName { get; private set; } = "";

    /// <summary>Whether the agent may only read: the options, the switch or WINFORMS_NT_MCP_READONLY (any of them).</summary>
    internal static bool ReadOnly
        => Options.ReadOnly || s_readOnly;

    private static bool s_readOnly;

    internal static DateTime Started { get; private set; }

    private static string Token { get; set; } = "";

    /// <summary>Application.EnableMcp: starts the agent (now, or once the platform exists).</summary>
    /// <summary>The options of Application.EnableMcp (none: enabled by WINFORMS_NT_MCP alone).</summary>
    internal static McpOptions Options { get; set; } = new();

    internal static void Enable(McpOptions options)
    {
        if (!IsSupported)
        {
            return;
        }

        lock (s_lock)
        {
            s_enabled = true;
            Options = options;
            s_requestedName ??= string.IsNullOrWhiteSpace(options.Name) ? null : options.Name.Trim();
        }

        Start();
    }

    /// <summary>
    ///  The platform was created: WINFORMS_NT_MCP starts the agent, and the runner's options on the command line
    ///  (--script, --do, --shot) start a script.
    /// </summary>
    internal static void OnPlatformReady()
    {
        if (!IsSupported)
        {
            return;
        }

        McpCommandLine.OnPlatformReady();

        string? variable = Environment.GetEnvironmentVariable("WINFORMS_NT_MCP")?.Trim();
        if (string.IsNullOrEmpty(variable) || variable is "0" or "false" or "off")
        {
            if (s_enabled)
            {
                Start();
            }

            return;
        }

        lock (s_lock)
        {
            s_enabled = true;
            if (variable is not ("1" or "true" or "on"))
            {
                s_requestedName ??= variable;
            }
        }

        Start();
    }

    private static void Start()
    {
        lock (s_lock)
        {
            if (s_started || !s_enabled)
            {
                return;
            }

            s_started = true;
        }

        Started = DateTime.UtcNow;
        Name = s_requestedName ?? Assembly.GetEntryAssembly()?.GetName().Name ?? "application";
        Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        Token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        s_readOnly = Environment.GetEnvironmentVariable("WINFORMS_NT_MCP_READONLY") is "1" or "true"
            || AppContext.TryGetSwitch("System.Windows.Forms.Mcp.ReadOnly", out bool readOnly) && readOnly;
        McpDiagnostics.Install();

        string? bridge = Environment.GetEnvironmentVariable(McpBridge.Variable);
        if (!string.IsNullOrEmpty(bridge) || OperatingSystem.IsBrowser() || OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS())
        {
            // No pipe can be served here (or the bridge was asked for): the application dials back to winforms-nt mcp bridge.
            McpBridgeClient.Start(bridge);
            return;
        }

        PipeName = $"wfnt-mcp-{Environment.ProcessId}-{Id}";
        var listening = new TaskCompletionSource();
        _ = Task.Run(() => ListenAsync(listening));
        try
        {
            // The entry is written once the pipe exists, so that whoever reads it can connect.
            if (listening.Task.Wait(TimeSpan.FromSeconds(5)))
            {
                McpRegistry.Write(Id, Entry());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or AggregateException)
        {
            Trace.WriteLine("WinForms-NT MCP: cannot register the application: " + ex.Message);
            return;
        }

        AppDomain.CurrentDomain.ProcessExit += (_, _) => OnExit();

        // A termination signal (kill, the end of a session) ends the process without ProcessExit: the entry is removed
        // and the exit record written here, then the signal's default action ends it.
        if (!OperatingSystem.IsWindows())
        {
            foreach (PosixSignal signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT, PosixSignal.SIGQUIT })
            {
                s_signals.Add(PosixSignalRegistration.Create(signal, context =>
                {
                    Environment.ExitCode = 128 + context.Signal switch { PosixSignal.SIGINT => 2, PosixSignal.SIGQUIT => 3, _ => 15 };
                    OnExit();
                }));
            }
        }
    }

    /// <summary>The registry entry (docs/MCP.md): who the application is, how to reach it and how to start it again.</summary>
    internal static JsonObject Entry()
    {
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var environment = new JsonObject();
        foreach (System.Collections.DictionaryEntry variable in Environment.GetEnvironmentVariables())
        {
            string key = (string)variable.Key;
            if (key.StartsWith("WINFORMS_NT_", StringComparison.Ordinal) || key is "DISPLAY" or "WAYLAND_DISPLAY" or "LANG" or "LC_ALL" or "DOTNET_ROOT" or "XAUTHORITY")
            {
                environment[key] = (string?)variable.Value;
            }
        }

        return new JsonObject
        {
            ["id"] = Id,
            ["name"] = Name,
            ["pid"] = Environment.ProcessId,
            ["started"] = McpRegistry.StartTime(process),
            ["pipe"] = PipeName,
            ["token"] = Token,
            ["protocol"] = McpRegistry.ProtocolVersion,
            ["platform"] = NTPlatform.IsInitialized ? NTPlatform.Current.Name : Environment.GetEnvironmentVariable("WINFORMS_NT_PLATFORM"),
            ["winforms_nt"] = typeof(McpAgent).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            ["runtime"] = Environment.Version.ToString(),
            ["readonly"] = ReadOnly,
            ["command"] = new JsonArray(Command().Select(a => (JsonNode)a).ToArray()),
            ["cwd"] = Environment.CurrentDirectory,
            ["launch"] = Environment.GetEnvironmentVariable("WINFORMS_NT_MCP_LAUNCH"),
            ["env"] = environment,
        };
    }

    /// <summary>
    ///  The command line that starts the application again: the one winforms-nt ran it with (AppContext data
    ///  winforms-nt.command), "dotnet App.dll ...", or the executable and its arguments.
    /// </summary>
    private static string[] Command()
    {
        if (AppContext.GetData("winforms-nt.command") is string[] { Length: > 0 } command)
        {
            return command;
        }

        string[] arguments = Environment.GetCommandLineArgs();
        string? executable = Environment.ProcessPath;
        if (executable is null)
        {
            return arguments;
        }

        string host = Path.GetFileNameWithoutExtension(executable);
        return host.Equals("dotnet", StringComparison.OrdinalIgnoreCase) ? [executable, .. arguments] : [executable, .. arguments.Skip(1)];
    }

    private static void OnExit()
    {
        try
        {
            McpRegistry.Delete(Id);
            McpDiagnostics.WriteExitRecord();
        }
        catch (Exception)
        {
            // Nothing to do at this point.
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // The pipe
    // ---------------------------------------------------------------------------------------------------------

    private static async Task ListenAsync(TaskCompletionSource listening)
    {
        while (true)
        {
            NamedPipeServerStream server;
            try
            {
                server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                listening.TrySetException(ex);
                Trace.WriteLine("WinForms-NT MCP: cannot open the pipe: " + ex.Message);
                return;
            }

            listening.TrySetResult();
            try
            {
                await server.WaitForConnectionAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException)
            {
                await server.DisposeAsync().ConfigureAwait(false);
                continue;
            }

            _ = Task.Run(() => ServeAsync(server));
        }
    }

    private static async Task ServeAsync(Stream stream)
    {
        Interlocked.Increment(ref s_connections);
        try
        {
            using var wire = new McpWire(stream);
            await ServeAsync(wire).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // The client went away.
        }
        finally
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            if (Interlocked.Decrement(ref s_connections) == 0)
            {
                // Keys or buttons a client held and did not release.
                _ = McpUi.RunAsync(() =>
                {
                    NTSyntheticInput.Reset();
                    return 0;
                }, TimeSpan.FromSeconds(5));
            }
        }
    }

    /// <summary>
    ///  Serves one connection: hello first (with the token of the entry), answered inline; then requests, each in a
    ///  task of its own and answered when done. Over the bridge one socket carries the requests of every client of the
    ///  application, so a slow request (wait, a screenshot of a busy UI) must not hold up the others. A pipe client
    ///  waits for each answer before it sends the next request, so for it nothing changes.
    /// </summary>
    internal static async Task ServeAsync(McpWire wire, bool authenticated = false)
    {
        var running = new List<Task>();
        string client = authenticated ? "bridge" : "unknown";
        try
        {
            while (await wire.ReadAsync().ConfigureAwait(false) is { } message)
            {
                JsonNode? id = message["id"];
                string? method = message["method"]?.GetValue<string>();
                JsonObject parameters = message["params"] as JsonObject ?? [];
                if (method == "hello" || !authenticated)
                {
                    JsonObject response;
                    if (method == "hello")
                    {
                        string token = parameters["token"]?.GetValue<string>() ?? "";
                        authenticated = authenticated || CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(token), System.Text.Encoding.UTF8.GetBytes(Token));
                        client = parameters["client"]?.GetValue<string>() is { Length: > 0 } named ? McpEngine.Shorten(named, 100) : "unknown";
                        response = authenticated
                            ? McpWire.Result(id, Hello())
                            : McpWire.Error(id, McpWire.Unauthorized, "wrong token");
                    }
                    else
                    {
                        response = McpWire.Error(id, McpWire.Unauthorized, "hello first");
                    }

                    if (id is not null)
                    {
                        await wire.WriteAsync(response).ConfigureAwait(false);
                    }

                    continue;
                }

                running.RemoveAll(task => task.IsCompleted);
                running.Add(Task.Run(() => AnswerAsync(wire, id, method, parameters, client)));
            }
        }
        finally
        {
            // The caller disposes the connection (and resets the synthetic input) once every request ended.
            await Task.WhenAll(running).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one request and writes its answer; a client that went away meanwhile gets none.</summary>
    private static async Task AnswerAsync(McpWire wire, JsonNode? id, string? method, JsonObject parameters, string client)
    {
        JsonObject response;
        try
        {
            response = McpWire.Result(id, method switch
            {
                "ping" => await PingAsync().ConfigureAwait(false),
                "call" => await McpTools.CallAsync(parameters["tool"]?.GetValue<string>() ?? "", parameters["args"] as JsonObject ?? [], client).ConfigureAwait(false),
                "exit" => await McpHooks.RunAsync("exit", [], client, _ => ExitAsync()).ConfigureAwait(false),
                _ => throw new McpToolException("unknown method " + method, McpWire.MethodNotFound),
            });
        }
        catch (McpToolException ex)
        {
            response = McpWire.Error(id, ex.Code, ex.Message);
        }
        catch (Exception ex)
        {
            response = McpWire.Error(id, McpWire.InternalError, ex.GetType().Name + ": " + ex.Message);
        }

        if (id is null)
        {
            return;
        }

        try
        {
            await wire.WriteAsync(response).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException or System.Net.WebSockets.WebSocketException)
        {
            // The client went away.
        }
    }

    private static JsonObject Hello() => new()
    {
        ["id"] = Id,
        ["name"] = Name,
        ["pid"] = Environment.ProcessId,
        ["protocol"] = McpRegistry.ProtocolVersion,
        ["platform"] = NTPlatform.IsInitialized ? NTPlatform.Current.Name : null,
        ["readonly"] = ReadOnly,
    };

    /// <summary>Answered here, not on the UI thread: a busy UI thread is reported, not waited for.</summary>
    private static async Task<JsonObject> PingAsync()
    {
        var watch = Stopwatch.StartNew();
        Task<int> forms = McpUi.RunAsync(() => Application.OpenForms.Count, TimeSpan.FromMilliseconds(1500));
        await Task.WhenAny(forms, Task.Delay(1500)).ConfigureAwait(false);
        bool responsive = forms.IsCompletedSuccessfully;
        return new JsonObject
        {
            ["name"] = Name,
            ["pid"] = Environment.ProcessId,
            ["platform"] = NTPlatform.IsInitialized ? NTPlatform.Current.Name : null,
            ["ui"] = !McpUi.HasUIThread ? "starting" : responsive ? "responsive" : "busy",
            ["ui_ms"] = responsive ? watch.ElapsedMilliseconds : null,
            ["forms"] = responsive ? forms.Result : null,
            ["uptime_s"] = (int)(DateTime.UtcNow - Started).TotalSeconds,
        };
    }

    /// <summary>Asks the application to end, as closing its main form would (FormClosing may cancel it).</summary>
    private static async Task<JsonObject> ExitAsync()
    {
        await McpUi.RunAsync(() =>
        {
            NTDispatcher.Post(() => Application.Exit());
            return 0;
        }, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        return new JsonObject { ["exiting"] = true };
    }
}
