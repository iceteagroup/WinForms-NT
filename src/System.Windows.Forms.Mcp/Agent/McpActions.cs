// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The actions of a control (docs/MCP.md, "Actions"), for the tools <c>actions</c> and <c>invoke</c>:
///  <list type="bullet">
///   <item>those of the control itself: the data controls of WinForms-NT implement <see cref="IAutomationActions"/> (the
///   *.Automation.cs files: select_cell, click_item, click_node...); an application's control may too;</item>
///   <item>those the application published with [AutomationAction] on public methods;</item>
///   <item>the input every control takes (click, double_click, right_click, focus...), run by McpTools.Invoke;</item>
///   <item>unless the switch System.Windows.Forms.Mcp.PublishedActionsOnly is set, its other public methods.</item>
///  </list>
///  On the UI thread.
/// </summary>
internal static class McpActions
{
    private const string PublishedOnlySwitch = "System.Windows.Forms.Mcp.PublishedActionsOnly";

    /// <summary>Whether invoke may only run the actions of the control and those published, not any public method.</summary>
    internal static bool PublishedOnly
        => McpAgent.Options.PublishedActionsOnly
            || AppContext.TryGetSwitch(PublishedOnlySwitch, out bool on) && on
            || Environment.GetEnvironmentVariable("WINFORMS_NT_MCP_ACTIONS") is "published";

    /// <summary>The input every control takes, and what it applies to (run by McpTools.Invoke).</summary>
    private static readonly (string Name, Func<object, bool> AppliesTo, string Description, McpParameter[] Parameters)[] s_input =
    [
        ("click", t => t is Control or ToolStripItem, "A real click in the middle (a tool strip item: PerformClick; one with a drop-down opens).", []),
        ("double_click", t => t is Control or ToolStripItem, "A real double click in the middle.", []),
        ("right_click", t => t is Control or ToolStripItem, "A real right click in the middle (a context menu opens).", []),
        ("focus", t => t is Control, "Gives it the keyboard focus.", []),
        ("scroll_into_view", t => t is Control { Parent: not null }, "Scrolls its container so that it is visible.", []),
        ("default_action", t => t is Control or ToolStripItem, "Its accessibility default action.", []),
        ("perform_click", t => t is IButtonControl or ToolStripItem, "PerformClick, without input.", []),
        ("close", t => t is Form, "Closes the form, as the user would (FormClosing runs).", []),
        ("menu", t => t is Form, "Opens a menu path of the form's MenuStrip and clicks its last item.", [new("value", "string", "The path: File > Export > PDF.", Required: true)]),
        ("expand", t => t is ToolStripDropDownItem, "Opens the drop-down.", []),
        ("collapse", t => t is ToolStripDropDownItem, "Closes the drop-down.", []),
    ];

    // ---------------------------------------------------------------------------------------------------------
    // Listing
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The actions of a target, for the tool "actions": each with where it comes from and its arguments' schema.</summary>
    internal static JsonObject List(object target)
    {
        var actions = new JsonArray();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string name, string description, JsonObject schema, string from)
        {
            if (names.Add(name))
            {
                actions.Add(new JsonObject { ["name"] = name, ["description"] = description, ["arguments"] = schema, ["from"] = from });
            }
        }

        // In the order invoke tries them.
        foreach (MethodInfo method in PublishedMethods(target.GetType()))
        {
            AutomationActionAttribute attribute = method.GetCustomAttribute<AutomationActionAttribute>()!;
            Add(attribute.Name ?? method.Name, attribute.Description, Schema(method.GetParameters()), "application");
        }

        if (target is IAutomationActions control)
        {
            string from = FromApplication(target, typeof(IAutomationActions)) ? "application" : "control";
            foreach (AutomationActionInfo action in control.GetActions())
            {
                Add(action.Name, action.Description, Schema(action.Parameters), from);
            }
        }

        foreach ((string name, Func<object, bool> appliesTo, string description, McpParameter[] parameters) in s_input)
        {
            if (appliesTo(target))
            {
                Add(name, description, new McpTool("action", McpToolScope.Server, false, "", parameters).Schema(), "input");
            }
        }

        return new JsonObject
        {
            ["target"] = McpEngine.Describe(target),
            ["actions"] = actions,
            ["public_methods"] = PublishedOnly
                ? "not allowed: only the actions above (PublishedActionsOnly)"
                : "allowed: invoke with the method's name and args (an array)",
        };
    }

    /// <summary>
    ///  Whether the application published actions for a control: [AutomationAction] methods, or an
    ///  <see cref="IAutomationActions"/> of its own (not the one of a WinForms-NT control). tree marks it.
    /// </summary>
    internal static bool Publishes(object target)
        => PublishedMethods(target.GetType()).Length > 0 || target is IAutomationActions && FromApplication(target, typeof(IAutomationActions));

    /// <summary>Whether an interface of a target is implemented by the application's code rather than WinForms-NT's.</summary>
    internal static bool FromApplication(object target, Type interfaceType)
    {
        try
        {
            InterfaceMapping map = target.GetType().GetInterfaceMap(interfaceType);
            return map.TargetMethods.Any(m => m.DeclaringType?.Assembly != typeof(Control).Assembly);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static readonly Dictionary<Type, MethodInfo[]> s_published = [];

    private static MethodInfo[] PublishedMethods(Type type)
    {
        lock (s_published)
        {
            if (!s_published.TryGetValue(type, out MethodInfo[]? methods))
            {
                methods = [.. type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .Where(m => !m.IsGenericMethodDefinition && m.GetCustomAttribute<AutomationActionAttribute>() is not null)];
                s_published[type] = methods;
            }

            return methods;
        }
    }

    private static JsonObject Schema(IEnumerable<ParameterInfo> parameters)
        => Schema([.. parameters.Select(p => (p.Name ?? "arg", p.ParameterType, (string?)null, !p.HasDefaultValue))]);

    private static JsonObject Schema(IEnumerable<AutomationActionParameter> parameters)
        => Schema([.. parameters.Select(p => (p.Name, p.Type, p.Description, p.Required))]);

    /// <summary>The JSON schema of typed arguments: integers, numbers, booleans, enums by name, arrays, any (object), text otherwise.</summary>
    private static JsonObject Schema((string Name, Type Type, string? Description, bool Required)[] parameters)
    {
        var properties = new JsonObject();
        foreach ((string name, Type type, string? description, _) in parameters)
        {
            JsonObject property = TypeSchema(Nullable.GetUnderlyingType(type) ?? type);
            if (description is not null)
            {
                property["description"] = description;
            }

            properties[name] = property;
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        string[] required = [.. parameters.Where(p => p.Required).Select(p => p.Name)];
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray([.. required.Select(r => (JsonNode)r)]);
        }

        return schema;

        static JsonObject TypeSchema(Type type)
        {
            if (type == typeof(object))
            {
                return [];
            }

            if (type == typeof(bool))
            {
                return new JsonObject { ["type"] = "boolean" };
            }

            if (type == typeof(int) || type == typeof(long) || type == typeof(short) || type == typeof(byte) || type == typeof(uint) || type == typeof(ulong) || type == typeof(ushort))
            {
                return new JsonObject { ["type"] = "integer" };
            }

            if (type == typeof(double) || type == typeof(float) || type == typeof(decimal))
            {
                return new JsonObject { ["type"] = "number" };
            }

            if (type.IsEnum)
            {
                return new JsonObject { ["type"] = "string", ["enum"] = new JsonArray([.. Enum.GetNames(type).Select(n => (JsonNode)n)]) };
            }

            if (type.IsArray)
            {
                return new JsonObject { ["type"] = "array", ["items"] = TypeSchema(type.GetElementType()!) };
            }

            return type == typeof(string)
                ? new JsonObject { ["type"] = "string" }
                : new JsonObject { ["type"] = "string", ["format"] = type.Name + " (as text, converted with its TypeConverter)" };
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Running
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  An action published for the target ([AutomationAction]) or of the control (<see cref="IAutomationActions"/>), if
    ///  it has one by that name. Its arguments: "arguments" {...} (else the call's own fields), "value" for the first,
    ///  "args" [...] in order for a method.
    /// </summary>
    internal static bool TryRun(object target, string action, JsonObject call, out JsonObject result)
    {
        JsonObject named = call["arguments"] as JsonObject ?? call;
        string name = action.Replace('-', '_');
        foreach (MethodInfo method in PublishedMethods(target.GetType()))
        {
            AutomationActionAttribute attribute = method.GetCustomAttribute<AutomationActionAttribute>()!;
            if (!(attribute.Name ?? method.Name).Equals(action, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            ParameterInfo[] parameters = method.GetParameters();
            JsonArray? positional = call["args"] as JsonArray;
            object?[] values = new object?[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                JsonNode? given = named[parameters[i].Name!] ?? (positional is not null && i < positional.Count ? positional[i] : null)
                    ?? (i == 0 ? call["value"] : null);
                values[i] = given is null
                    ? parameters[i].HasDefaultValue ? parameters[i].DefaultValue : throw new McpToolException($"the argument '{parameters[i].Name}' is needed")
                    : McpEngine.ConvertTo(given, parameters[i].ParameterType);
            }

            result = Result(target, attribute.Name ?? method.Name, method.Invoke(target, values));
            return true;
        }

        if (target is IAutomationActions control
            && control.GetActions().FirstOrDefault(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } info)
        {
            var arguments = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (int i = 0; i < info.Parameters.Count; i++)
            {
                AutomationActionParameter parameter = info.Parameters[i];
                JsonNode? given = named[parameter.Name] ?? (i == 0 ? call["value"] : null);
                if (given is null)
                {
                    if (parameter.Required)
                    {
                        throw new McpToolException($"the argument '{parameter.Name}' is needed ({parameter.Description})");
                    }

                    continue;
                }

                arguments[parameter.Name] = McpEngine.ConvertTo(given, parameter.Type);
            }

            try
            {
                result = Result(target, info.Name, control.Invoke(info.Name, arguments));
            }
            catch (NTAutomationException ex)
            {
                throw new McpToolException(ex.Message);
            }

            return true;
        }

        result = [];
        return false;
    }

    /// <summary>The answer of an action: what it returned, its fields at the top when it returned a dictionary.</summary>
    private static JsonObject Result(object target, string action, object? returned)
    {
        var result = new JsonObject { ["done"] = action, ["target"] = McpEngine.Describe(target) };
        if (returned is IDictionary)
        {
            if (McpEngine.ToJson(returned) is JsonObject fields)
            {
                foreach ((string key, JsonNode? value) in fields.ToList())
                {
                    fields.Remove(key);
                    result[key] = value;
                }
            }
        }
        else if (returned is not null)
        {
            result["result"] = McpEngine.ToJson(returned);
        }

        return result;
    }
}
