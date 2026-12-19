using System.IO.Pipes;
using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace WinFormsNT.Run.Mcp;

/// <summary>A connection to one application: its pipe, the hello with the token of its registry entry, then requests.</summary>
internal sealed class McpClient : IAsyncDisposable
{
    private readonly NamedPipeClientStream _pipe;
    private readonly McpWire _wire;
    private int _nextId;

    private McpClient(NamedPipeClientStream pipe)
    {
        _pipe = pipe;
        _wire = new McpWire(pipe);
    }

    public static async Task<McpClient> ConnectAsync(JsonObject entry, TimeSpan timeout)
    {
        string pipeName = entry["pipe"]?.GetValue<string>() ?? throw new McpToolException("the registry entry has no pipe");
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            using var cancellation = new CancellationTokenSource(timeout);
            await pipe.ConnectAsync(cancellation.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException or UnauthorizedAccessException)
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw new McpToolException($"cannot connect to {entry["name"]} (pid {entry["pid"]}): {ex.Message}", McpWire.Busy);
        }

        var client = new McpClient(pipe);
        await client.RequestAsync("hello", new JsonObject
        {
            ["token"] = entry["token"]?.GetValue<string>(),
            ["protocol"] = McpRegistry.ProtocolVersion,
            ["client"] = "winforms-nt " + Program.Version,
        }, timeout).ConfigureAwait(false);
        return client;
    }

    /// <summary>A request; its result, or <see cref="McpToolException"/> with the application's error.</summary>
    public async Task<JsonObject> RequestAsync(string method, JsonObject? parameters, TimeSpan timeout)
    {
        int id = ++_nextId;
        await _wire.WriteAsync(McpWire.Request(id, method, parameters)).ConfigureAwait(false);
        using var cancellation = new CancellationTokenSource(timeout);
        while (true)
        {
            JsonObject? message;
            try
            {
                message = await _wire.ReadAsync(cancellation.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new McpToolException($"no answer to {method} within {timeout.TotalSeconds:0} s", McpWire.Busy);
            }

            if (message is null)
            {
                throw new McpToolException("the application closed the connection (it may have ended)");
            }

            if (message["id"]?.GetValue<int>() != id)
            {
                continue;
            }

            if (message["error"] is JsonObject error)
            {
                throw new McpToolException(error["message"]?.GetValue<string>() ?? "error", error["code"]?.GetValue<int>() ?? McpWire.ToolFailed);
            }

            return message["result"] as JsonObject ?? [];
        }
    }

    public Task<JsonObject> CallAsync(string tool, JsonObject args, TimeSpan timeout)
        => RequestAsync("call", new JsonObject { ["tool"] = tool, ["args"] = args }, timeout);

    public async ValueTask DisposeAsync()
    {
        _wire.Dispose();
        await _pipe.DisposeAsync().ConfigureAwait(false);
    }
}
