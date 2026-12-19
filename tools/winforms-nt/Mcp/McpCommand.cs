using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using WinFormsNT.Mcp;

namespace WinFormsNT.Run.Mcp;

/// <summary>
///  winforms-nt mcp: the MCP server (no command, or serve), the loopback bridge (bridge), and every tool from the
///  command line (docs/MCP.md):
///
///    winforms-nt mcp list
///    winforms-nt mcp launch path/to/App.dll --platform headless
///    winforms-nt mcp screenshot -o shot.png
///    winforms-nt mcp invoke okButton click
///    winforms-nt mcp set nameBox Text "Around the Corner"
///    winforms-nt mcp keyboard Control+S --app Notes#2
/// </summary>
internal static class McpCommand
{
    /// <summary>The application the server is attached to, and the CLI's default application.</summary>
    internal const string AppVariable = "WINFORMS_NT_MCP_APP";

    private const int ToolFailed = 1;
    private const int NoApplication = 6;

    public static int Execute(string[] args)
    {
        if (args.Length == 0 || args[0] is "serve" or "--app" || args[0].StartsWith("--app=", StringComparison.Ordinal))
        {
            // winforms-nt mcp [serve] [--app <pid|id|name>]: the server, attached to one application when one is named
            // (an assistant started by an application passes its pid).
            string? pinned = Environment.GetEnvironmentVariable(AppVariable);
            string[] options = args.Length > 0 && args[0] == "serve" ? args[1..] : args;
            for (int i = 0; i < options.Length; i++)
            {
                if (options[i] == "--app" && i + 1 < options.Length)
                {
                    pinned = options[++i];
                }
                else if (options[i].StartsWith("--app=", StringComparison.Ordinal))
                {
                    pinned = options[i][6..];
                }
                else
                {
                    Console.Error.WriteLine(Program.Prefix + $"mcp serve: unknown option '{options[i]}' (--app <pid|id|name>)");
                    return ExitCodes.Usage;
                }
            }

            return McpServer.RunAsync(string.IsNullOrWhiteSpace(pinned) ? null : pinned.Trim()).GetAwaiter().GetResult();
        }

        switch (args[0])
        {
            case "help" or "--help" or "-h":
                return args.Length > 1 ? HelpTool(args[1]) : Help(Console.Out, 0);
            case "tools":
                foreach (McpTool tool in McpCatalog.Tools)
                {
                    Console.Out.WriteLine($"  {tool.CliName,-16} {FirstSentence(tool.Description)}");
                }

                return 0;
            case "bridge":
                return McpBridgeServer.RunAsync(args[1..]).GetAwaiter().GetResult();
            case "schema":
                Console.Out.WriteLine(McpServer.ToolList().ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                return 0;
        }

        McpTool? found = McpCatalog.Find(args[0]);
        if (found is null)
        {
            Console.Error.WriteLine(Program.Prefix + $"mcp: unknown command '{args[0]}' (winforms-nt mcp help, winforms-nt mcp tools)");
            return ExitCodes.Usage;
        }

        JsonObject arguments;
        string? output;
        bool json;
        try
        {
            arguments = Parse(found, args[1..], out output, out json);
        }
        catch (Exception ex) when (ex is McpToolException or JsonException or FormatException or IOException)
        {
            Console.Error.WriteLine(Program.Prefix + $"mcp {found.CliName}: {ex.Message}");
            return ExitCodes.Usage;
        }

        // A picture: saved where -o says, or as <name>.png in the current directory.
        if (found.Name == "screenshot" && arguments["path"] is null)
        {
            arguments["path"] = Path.GetFullPath(output ?? $"screenshot-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.png");
        }

        // An application started from the command line keeps running after it: it must not hold the command's standard
        // output (winforms-nt mcp launch ... | jq, $(...) would wait for its end). Its output stays readable with logs.
        var hub = new McpHub { RedirectOutput = true, DefaultApp = Environment.GetEnvironmentVariable(AppVariable) };
        try
        {
            JsonObject result = hub.CallAsync(found.Name, arguments).GetAwaiter().GetResult();
            Print(found, result, json);
            return found.Name == "run" && result["failed"]?.GetValue<int>() > 0 ? ExitCodes.ScriptFailed : 0;
        }
        catch (McpToolException ex)
        {
            Console.Error.WriteLine(Program.Prefix + $"mcp {found.CliName}: {ex.Message}");
            return ex.Message.StartsWith("no WinForms-NT application", StringComparison.Ordinal) || ex.Message.StartsWith("no application", StringComparison.Ordinal)
                ? NoApplication : ToolFailed;
        }
    }

    /// <summary>
    ///  The arguments of a tool from the command line: positional ones in the order of the catalog (the last takes the
    ///  rest of the line), --name value or --name=value, a flag alone for true, --json '{...}' for all at once,
    ///  @file for the contents of a file; --app, -o (a picture's file), --raw (the JSON result).
    /// </summary>
    internal static JsonObject Parse(McpTool tool, string[] args, out string? output, out bool raw)
    {
        output = null;
        raw = false;
        var result = new JsonObject();
        var positional = new List<string>();
        IEnumerable<McpParameter> all = tool.Scope == McpToolScope.Application || tool.Name is "apps_restart" or "apps_terminate"
            ? tool.Parameters.Prepend(McpCatalog.App) : tool.Parameters;
        Dictionary<string, McpParameter> byName = all.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            if (arg is "-o" or "--output")
            {
                output = i + 1 < args.Length ? args[++i] : throw new McpToolException("-o needs a file");
                continue;
            }

            if (arg is "--raw")
            {
                raw = true;
                continue;
            }

            if (arg == "--json")
            {
                string text = i + 1 < args.Length ? ReadValue(args[++i]) : throw new McpToolException("--json needs an object");
                foreach ((string key, JsonNode? value) in JsonNode.Parse(text) as JsonObject ?? throw new McpToolException("--json needs an object"))
                {
                    result[key] = value?.DeepClone();
                }

                continue;
            }

            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Length > 2)
            {
                string name = arg[2..].Replace('-', '_');
                string? value = null;
                int equals = name.IndexOf('=');
                if (equals >= 0)
                {
                    value = arg[(arg.IndexOf('=') + 1)..];
                    name = name[..equals];
                }

                McpParameter parameter = byName.GetValueOrDefault(name) ?? throw new McpToolException($"unknown option --{name.Replace('_', '-')} (winforms-nt mcp help {tool.CliName})");
                if (value is null)
                {
                    if (parameter.Type == "boolean" && (i + 1 >= args.Length || args[i + 1] is not ("true" or "false")))
                    {
                        value = "true";
                    }
                    else
                    {
                        value = i + 1 < args.Length ? args[++i] : throw new McpToolException($"--{name} needs a value");
                    }
                }

                result[parameter.Name] = Typed(parameter, ReadValue(value));
                continue;
            }

            positional.Add(arg);
        }

        // run with a file: winforms-nt mcp run steps.script (run has no positional argument otherwise).
        if (tool.Name == "run" && result["script"] is null && result["steps"] is null && positional.Count == 1 && File.Exists(positional[0]))
        {
            result["script"] = File.ReadAllText(positional[0]);
            positional.Clear();
        }

        McpParameter[] slots = [.. tool.Parameters.Where(p => p.Positional && !result.ContainsKey(p.Name))];
        for (int i = 0; i < positional.Count; i++)
        {
            if (slots.Length == 0)
            {
                throw new McpToolException($"'{positional[i]}': {tool.CliName} takes no more arguments");
            }

            if (i >= slots.Length - 1)
            {
                // The last positional argument is the rest of the line: set nameBox Text Around the Corner.
                result[slots[^1].Name] = Typed(slots[^1], ReadValue(string.Join(" ", positional.Skip(slots.Length - 1))));
                break;
            }

            result[slots[i].Name] = Typed(slots[i], ReadValue(positional[i]));
        }

        foreach (McpParameter parameter in tool.Parameters.Where(p => p.Required))
        {
            if (!result.ContainsKey(parameter.Name))
            {
                throw new McpToolException($"{parameter.Name} is needed ({parameter.Description})");
            }
        }

        return result;
    }

    private static string ReadValue(string value)
        => value.StartsWith('@') && value.Length > 1 && File.Exists(value[1..]) ? File.ReadAllText(value[1..]) : value;

    private static JsonNode? Typed(McpParameter parameter, string value)
    {
        switch (parameter.Type)
        {
            case "integer":
                return int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
            case "number":
                return double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);
            case "boolean":
                return value is "true" or "1" or "yes";
            case "string[]":
                return value.TrimStart().StartsWith('[')
                    ? JsonNode.Parse(value)
                    : new JsonArray(value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(v => (JsonNode)v).ToArray());
            case "object" or "object[]":
                return JsonNode.Parse(value);
            case "any":
                // JSON when it is JSON (42, true, {"x": 1}, "quoted"), else the text.
                try
                {
                    return value.Length > 0 && (char.IsDigit(value[0]) || value[0] is '-' or '{' or '[' or '"' || value is "true" or "false" or "null")
                        ? JsonNode.Parse(value)
                        : value;
                }
                catch (JsonException)
                {
                    return value;
                }

            default:
                return value;
        }
    }

    private static void Print(McpTool tool, JsonObject result, bool raw)
    {
        if (raw)
        {
            Console.Out.WriteLine(result.ToJsonString());
            return;
        }

        switch (tool.Name)
        {
            case "apps_list":
            {
                JsonArray apps = result["apps"] as JsonArray ?? [];
                if (apps.Count == 0)
                {
                    Console.Out.WriteLine("No WinForms-NT application with MCP is running (registry: " + result["directory"] + ").");
                }
                else
                {
                    Console.Out.WriteLine($"{"APP",-24} {"PID",7} {"PLATFORM",-10} {"STATE",-12} {"FORMS",5}  ID");
                    foreach (JsonNode? app in apps)
                    {
                        Console.Out.WriteLine($"{app?["app"],-24} {app?["pid"],7} {app?["platform"],-10} {app?["state"],-12} {app?["forms"],5}  {app?["id"]}");
                    }
                }

                foreach (JsonNode? ended in result["recently_ended"] as JsonArray ?? [])
                {
                    Console.Out.WriteLine($"ended: {ended?["name"]} ({ended?["id"]}) at {ended?["ended"]}, exit code {ended?["exit_code"]}, {ended?["exceptions"]} exceptions");
                }

                return;
            }

            case "run" when result["results"] is JsonArray steps:
                foreach (JsonNode? step in steps)
                {
                    string label = step?["line"]?.ToString() ?? step?["tool"]?.ToString() ?? "";
                    if (step?["ok"]?.GetValue<bool>() == true)
                    {
                        Console.Out.WriteLine($"  ok {step["step"]}: {label}" + (step["message"] is { } message ? "  " + message : ""));
                    }
                    else
                    {
                        Console.Out.WriteLine($"  FAILED {step?["step"]}: {label}: {step?["error"]}");
                    }
                }

                Console.Out.WriteLine(result["failed"]?.GetValue<int>() is 0 ? $"{steps.Count} steps passed" : $"{result["failed"]} FAILED of {steps.Count} steps");
                return;
        }

        Console.Out.WriteLine(result.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    private static string FirstSentence(string text)
    {
        int end = text.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? text[..(end + 1)] : text;
    }

    private static int HelpTool(string name)
    {
        McpTool? tool = McpCatalog.Find(name);
        if (tool is null)
        {
            Console.Error.WriteLine(Program.Prefix + $"mcp: unknown tool '{name}'");
            return ExitCodes.Usage;
        }

        string positional = string.Join(" ", tool.Parameters.Where(p => p.Positional).Select(p => p.Required ? $"<{p.Name}>" : $"[{p.Name}]"));
        Console.Out.WriteLine($"winforms-nt mcp {tool.CliName} {positional} [options]" + (tool.Aliases is { Length: > 0 } aliases ? $"   (also: {string.Join(", ", aliases)})" : ""));
        Console.Out.WriteLine();
        Console.Out.WriteLine(tool.Description);
        Console.Out.WriteLine();
        IEnumerable<McpParameter> parameters = tool.Scope == McpToolScope.Application || tool.Name is "apps_restart" or "apps_terminate" ? tool.Parameters.Prepend(McpCatalog.App) : tool.Parameters;
        foreach (McpParameter parameter in parameters)
        {
            string values = parameter.Values is { } list ? $" ({string.Join(", ", list)})" : "";
            Console.Out.WriteLine($"  --{parameter.Name.Replace('_', '-'),-14} {parameter.Type,-9} {parameter.Description}{values}{(parameter.Required ? " Required." : "")}");
        }

        if (tool.Name == "screenshot")
        {
            Console.Out.WriteLine("  -o <file>                  where to save the picture (default: screenshot-<time>.png)");
        }

        Console.Out.WriteLine("  --json '{...}'             all arguments as JSON; @file reads a value from a file; --raw prints the JSON result");
        return 0;
    }

    private static int Help(TextWriter output, int code)
    {
        output.WriteLine("""
            winforms-nt mcp                      the MCP server "winforms-nt" on standard input and output, for AI agents.
                                                 Register it once: claude mcp add winforms-nt -- winforms-nt mcp
            winforms-nt mcp --app <pid|id|name>  the server attached to one application (an assistant started by the
                                                 application passes its pid; WINFORMS_NT_MCP_APP does the same): every
                                                 tool acts on it, and it is waited for while it is still starting
            winforms-nt mcp <tool> [arguments]   a tool from the command line (the same as the MCP tools)
            winforms-nt mcp tools                the tools; winforms-nt mcp help <tool>: one tool and its arguments
            winforms-nt mcp schema               the tools as the MCP server lists them (JSON)
            winforms-nt mcp bridge [--port <n>]  the loopback bridge for browser, Android and iOS applications

            Applications take part when they call Application.EnableMcp() or run with WINFORMS_NT_MCP=1 (or a name);
            winforms-nt run --mcp App.exe for a compiled Windows build. They register in a per-user directory
            (WINFORMS_NT_MCP_DIR overrides it), any number of them, started in any order.

            Examples:
              winforms-nt mcp launch samples/AllControls/bin/Debug/AllControls.dll --platform headless
              winforms-nt mcp list
              winforms-nt mcp tree --depth 3
              winforms-nt mcp screenshot -o shot.png
              winforms-nt mcp invoke OK click
              winforms-nt mcp set nameBox Text "Around the Corner"
              winforms-nt mcp keyboard Control+S
              winforms-nt mcp run steps.script
              winforms-nt mcp terminate --app AllControls

            Arguments: positional ones as "winforms-nt mcp help <tool>" shows; --name value; --app <name|name#2|pid|id>
            for the application (default: the only one running); --raw for the JSON result.
            Exit code: 0, 1 the tool failed, 2 wrong command line, 3 a step of run failed, 6 no such application.

            Documentation: https://github.com/iceteagroup/WinForms-NT/blob/main/docs/MCP.md
            """);
        return code;
    }
}
