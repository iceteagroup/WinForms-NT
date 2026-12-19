// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  Runs every MCP call through the application's hooks (<see cref="McpOptions.BeforeCall"/>,
///  <see cref="McpOptions.AfterCall"/>; docs/MCP.md, "Hooks"): before, the handlers may change the arguments, refuse
///  the call or answer it; after, they see the answer and may replace it. Both on the UI thread. A call waits while the
///  "before" handlers of another run, so that a call cannot get past a handler that asks the user (it cannot click the
///  question away).
/// </summary>
internal static class McpHooks
{
    /// <summary>How long a "before" handler may take (it may ask the user).</summary>
    private static readonly TimeSpan s_handlerTimeout = TimeSpan.FromMinutes(10);

    /// <summary>A refused call (BeforeCall, or a policy of the application).</summary>
    internal const int Refused = -32004;

    private static readonly SemaphoreSlim s_before = new(1, 1);
    private static long s_lastId;

    internal static async Task<JsonObject> RunAsync(string tool, JsonObject arguments, string client, Func<JsonObject, Task<JsonObject>> call)
    {
        McpOptions options = McpAgent.Options;
        if (options.BeforeCall is null && options.AfterCall is null)
        {
            return await call(arguments).ConfigureAwait(false);
        }

        long id = Interlocked.Increment(ref s_lastId);
        DateTime time = DateTime.UtcNow;
        var watch = Stopwatch.StartNew();
        var calling = new McpCall(id, tool, arguments, client, time);

        string outcome = "ran";
        JsonObject? result = null;
        string? error = null;
        int code = McpWire.ToolFailed;

        await s_before.WaitAsync().ConfigureAwait(false);
        try
        {
            await McpUi.RunAsync(() =>
            {
                options.BeforeCall?.Invoke(calling);
                return 0;
            }, s_handlerTimeout).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not McpToolException)
        {
            // Fails closed: a handler that cannot decide refuses the call.
            calling.Refuse($"the application's BeforeCall hook failed: {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            s_before.Release();
        }

        if (calling.RefusalReason is { } reason)
        {
            outcome = "refused";
            error = "refused by the application: " + reason;
            code = Refused;
        }
        else if (calling.Handled)
        {
            outcome = "handled";
            result = calling.Result ?? [];
        }
        else
        {
            try
            {
                result = await call(calling.Arguments).ConfigureAwait(false);
            }
            catch (McpToolException ex)
            {
                error = ex.Message;
                code = ex.Code;
                if (ex.Code == McpWire.ReadOnly)
                {
                    outcome = "refused";
                }
            }
        }

        var called = new McpCallResult(id, tool, calling.Arguments, client, time, watch.Elapsed, result, error, outcome);
        try
        {
            await McpUi.RunAsync(() =>
            {
                options.AfterCall?.Invoke(called);
                return 0;
            }, s_handlerTimeout).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not McpToolException)
        {
            throw new McpToolException($"the application's AfterCall hook failed: {ex.GetType().Name}: {ex.Message}");
        }

        if (called.Error is { } failure)
        {
            throw new McpToolException(failure, called.Error == error ? code : McpWire.ToolFailed);
        }

        return called.Result ?? [];
    }
}
