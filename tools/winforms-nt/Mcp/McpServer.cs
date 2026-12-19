using System.Text.Json;
using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace WinFormsNT.Run.Mcp;

/// <summary>
///  The MCP server "winforms-nt" over standard input and output (newline-delimited JSON-RPC, the stdio transport of
///  the Model Context Protocol): initialize, tools/list, tools/call, ping. The tools are <see cref="McpCatalog"/>.
/// </summary>
internal static class McpServer
{
    private static readonly string[] s_protocolVersions = ["2025-06-18", "2025-03-26", "2024-11-05"];

    private const string Instructions = """
        Drives WinForms-NT (Windows Forms) applications that run with MCP enabled, on any backend (headless included).
        Start with apps_list (or apps_launch to start one; platform "headless" needs no display). Then: windows_list and
        tree to see the UI (ids like #c12 address controls), screenshot to look at it, props_get/props_set, invoke
        (click, select, menu...), mouse and keyboard for real input, wait (ready, idle, form, property) after actions
        that change the UI, exceptions to see what failed, run for a sequence. Targets: a control's Name, its text,
        type:ClassName, a path Form/panel/control, or an id from tree/find.
        """;

    /// <summary>The server; attached to one application when <paramref name="pinned"/> names it (its pid, id or name).</summary>
    public static async Task<int> RunAsync(string? pinned = null)
    {
        Stream input = Console.OpenStandardInput();
        Stream output = Console.OpenStandardOutput();

        // Nothing else may write to the standard output: it is the protocol.
        Console.SetOut(Console.Error);
        var hub = new McpHub { RedirectOutput = true, Pinned = pinned };
        using var wire = new McpWire(input, output);
        var pending = new List<Task>();
        while (await wire.ReadAsync().ConfigureAwait(false) is { } message)
        {
            // Requests are answered concurrently: a long wait does not hold up a screenshot.
            pending.RemoveAll(t => t.IsCompleted);
            pending.Add(Task.Run(() => HandleAsync(wire, hub, message)));
        }

        await Task.WhenAll(pending).ConfigureAwait(false);
        return 0;
    }

    private static async Task HandleAsync(McpWire wire, McpHub hub, JsonObject message)
    {
        JsonNode? id = message["id"];
        string? method = message["method"]?.GetValue<string>();
        JsonObject parameters = message["params"] as JsonObject ?? [];
        if (method is null)
        {
            // A response to a request of ours (none are sent) or garbage.
            return;
        }

        JsonObject? response;
        try
        {
            response = method switch
            {
                "initialize" => McpWire.Result(id, Initialize(parameters, hub.Pinned)),
                "ping" => McpWire.Result(id, new JsonObject()),
                "tools/list" => McpWire.Result(id, new JsonObject { ["tools"] = ToolList(hub.Pinned is not null) }),
                "tools/call" => McpWire.Result(id, await CallAsync(hub, parameters).ConfigureAwait(false)),
                "resources/list" => McpWire.Result(id, new JsonObject { ["resources"] = new JsonArray() }),
                "prompts/list" => McpWire.Result(id, new JsonObject { ["prompts"] = new JsonArray() }),
                _ when method.StartsWith("notifications/", StringComparison.Ordinal) => null,
                _ => McpWire.Error(id, McpWire.MethodNotFound, "unknown method " + method),
            };
        }
        catch (Exception ex)
        {
            response = McpWire.Error(id, McpWire.InternalError, ex.Message);
        }

        if (response is not null && id is not null)
        {
            await wire.WriteAsync(response).ConfigureAwait(false);
        }
    }

    private static JsonObject Initialize(JsonObject parameters, string? pinned)
    {
        string? requested = parameters["protocolVersion"]?.GetValue<string>();
        return new JsonObject
        {
            ["protocolVersion"] = requested is not null && s_protocolVersions.Contains(requested) ? requested : s_protocolVersions[0],
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject { ["listChanged"] = false } },
            ["serverInfo"] = new JsonObject { ["name"] = "winforms-nt", ["title"] = "WinForms-NT", ["version"] = Program.Version },
            ["instructions"] = pinned is null ? Instructions : Instructions + $"""

                This server is attached to one application ({pinned}): every tool acts on it, the tools take no app
                argument, and there are no tools to start or end applications. Start with app_info and windows_list.
                """,
        };
    }

    /// <summary>The tools; <paramref name="pinned"/>: those of one application, without the app argument.</summary>
    internal static JsonArray ToolList(bool pinned = false)
    {
        var tools = new JsonArray();
        foreach (McpTool tool in McpCatalog.Tools.Where(t => !pinned || t.Scope == McpToolScope.Application))
        {
            tools.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                ["inputSchema"] = tool.Schema(includeApp: !pinned),
                ["annotations"] = new JsonObject
                {
                    ["readOnlyHint"] = !tool.Changes && tool.Name is not ("apps_launch" or "apps_restart" or "apps_terminate"),
                    ["destructiveHint"] = tool.Name is "apps_terminate" or "apps_restart",
                    ["openWorldHint"] = false,
                },
            });
        }

        return tools;
    }

    /// <summary>tools/call: the result as text (JSON) and, for a picture, as image content; a failure as isError.</summary>
    private static async Task<JsonObject> CallAsync(McpHub hub, JsonObject parameters)
    {
        string name = parameters["name"]?.GetValue<string>() ?? "";
        JsonObject args = parameters["arguments"] as JsonObject ?? [];
        try
        {
            JsonObject result = await hub.CallAsync(name, (JsonObject)args.DeepClone()).ConfigureAwait(false);
            var content = new JsonArray();
            if (result["image"] is JsonObject image)
            {
                result.Remove("image");
                content.Add(new JsonObject { ["type"] = "image", ["data"] = image["data"]?.DeepClone(), ["mimeType"] = image["mime"]?.DeepClone() ?? "image/png" });
            }

            content.Insert(0, new JsonObject { ["type"] = "text", ["text"] = result.ToJsonString(McpWire.Compact) });
            return new JsonObject { ["content"] = content };
        }
        catch (Exception ex) when (ex is McpToolException or JsonException or InvalidOperationException or FormatException or IOException)
        {
            return new JsonObject
            {
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = ex.Message }),
                ["isError"] = true,
            };
        }
    }
}
