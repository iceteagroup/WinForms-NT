// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace WinFormsNT.Mcp;

/// <summary>Where a tool runs: in winforms-nt mcp itself (discovery, processes) or in the application.</summary>
internal enum McpToolScope
{
    Server,
    Application,
}

/// <summary>An argument of a tool: its JSON type, and whether the CLI takes it by position.</summary>
internal sealed record McpParameter(string Name, string Type, string Description, bool Required = false, bool Positional = false, string[]? Values = null);

/// <summary>A tool: what the MCP server lists, what the CLI accepts, what the application implements.</summary>
internal sealed record McpTool(string Name, McpToolScope Scope, bool Changes, string Description, McpParameter[] Parameters, string[]? Aliases = null)
{
    /// <summary>The name on the command line: apps_list is "apps-list" (and its aliases: "list").</summary>
    public string CliName => Name.Replace('_', '-');

    /// <summary>The JSON schema of the arguments (MCP inputSchema).</summary>
    public JsonObject Schema(bool includeApp = true)
    {
        var properties = new JsonObject();
        IEnumerable<McpParameter> parameters = includeApp && (Scope == McpToolScope.Application || Name is "apps_restart" or "apps_terminate")
            ? Parameters.Prepend(McpCatalog.App)
            : Parameters;
        foreach (McpParameter parameter in parameters)
        {
            var property = new JsonObject { ["description"] = parameter.Description };
            switch (parameter.Type)
            {
                case "any":
                    break;
                case "string[]":
                    property["type"] = "array";
                    property["items"] = new JsonObject { ["type"] = "string" };
                    break;
                case "object[]":
                    property["type"] = "array";
                    property["items"] = new JsonObject { ["type"] = "object" };
                    break;
                default:
                    property["type"] = parameter.Type;
                    break;
            }

            if (parameter.Values is { } values)
            {
                property["enum"] = new JsonArray(values.Select(v => (JsonNode)v).ToArray());
            }

            properties[parameter.Name] = property;
        }

        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        string[] required = Parameters.Where(p => p.Required).Select(p => p.Name).ToArray();
        if (required.Length > 0)
        {
            schema["required"] = new JsonArray(required.Select(r => (JsonNode)r).ToArray());
        }

        return schema;
    }
}

/// <summary>
///  The tools of the winforms-nt MCP server (docs/MCP.md, "Tools"): one table for the MCP tools/list, the CLI and
///  the application. Shared source.
/// </summary>
internal static class McpCatalog
{
    /// <summary>The application a tool addresses (added to every application tool).</summary>
    public static readonly McpParameter App = new("app", "string",
        "The application: its name, name#2 for the second instance, its pid or its id (apps_list). Default: the only application running, else the one used last.");

    private static McpParameter Target(string description = "The control, tool strip item or form: its Name, type:ClassName, its text, a path Form/panel/control, or an id (#c12) from tree or find.", bool required = false)
        => new("target", "string", description, required, Positional: true);

    private static readonly McpParameter s_timeout = new("timeout", "integer", "How long to wait, in milliseconds.");

    public static readonly McpTool[] Tools =
    [
        // ---- winforms-nt mcp itself ----
        new("apps_list", McpToolScope.Server, false,
            "Lists the running WinForms-NT applications with MCP enabled (any backend, headless included): name, id, pid, backend, forms, state. Applications register themselves; start order does not matter.",
            [], ["list", "ls"]),
        new("apps_wait", McpToolScope.Server, false,
            "Waits until an application with this name registers itself (it may be started by someone else), and returns it.",
            [new("name", "string", "The application's name.", Positional: true), s_timeout], ["wait-app"]),
        new("apps_launch", McpToolScope.Server, false,
            "Starts an application with MCP enabled and returns it once its UI is ready: a WinForms-NT application (App.dll, its executable, or a folder) or an unmodified net*-windows build (run through winforms-nt). Use platform 'headless' for no display.",
            [
                new("path", "string", "The application: App.dll, App.exe / App, or its folder.", Required: true, Positional: true),
                new("args", "string[]", "Arguments for the application."),
                new("name", "string", "The name it registers under (default: the assembly name)."),
                new("platform", "string", "The backend (default: the system's; headless when there is no display).", Values: ["headless", "wayland", "x11", "sdl", "win32", "windows", "mac", "macos"]),
                new("scale", "number", "Device scale (1.5, 2...): the headless window scale, or WINFORMS_NT_SCALE on a display."),
                new("screen", "string", "Headless: the size of the virtual screen, WIDTHxHEIGHT (default 1920x1080)."),
                new("theme", "string", "A WinForms-NT theme (windows11-dark, classic, macos, gnome...)."),
                new("culture", "string", "The culture (de-DE...): LANG and the UI culture."),
                new("env", "object", "More environment variables."),
                new("cwd", "string", "The working directory (default: the application's folder)."),
                new("wait", "boolean", "Wait until the UI is ready (default true)."),
                s_timeout,
            ], ["launch", "start"]),
        new("apps_restart", McpToolScope.Server, false,
            "Ends an application and starts it again with the same command line, directory and WINFORMS_NT_* variables; also one winforms-nt did not start.",
            [new("wait", "boolean", "Wait until the UI is ready (default true)."), s_timeout], ["restart"]),
        new("apps_terminate", McpToolScope.Server, false,
            "Ends an application: asks it to exit (Application.Exit), then ends the process if it does not within the timeout.",
            [new("force", "boolean", "End the process at once."), s_timeout], ["terminate", "kill", "stop"]),

        // ---- the application ----
        new("app_info", McpToolScope.Application, false,
            "The application: backend, screens, scale, theme, culture, open forms, whether the UI is idle, readonly.",
            [], ["info"]),
        new("windows_list", McpToolScope.Application, false,
            "The top-level windows (forms, dialogs, message boxes, open menus, popups): id, kind, title, bounds, owner, modal, active.",
            [], ["windows"]),
        new("tree", McpToolScope.Application, false,
            "The control tree of a form or control (tool strip items included): id, type, name, text, bounds, visible, enabled, focused, children.",
            [
                Target("The root: a form or control (default: every open form)."),
                new("depth", "integer", "How deep (default 12)."),
                new("properties", "string[]", "More properties to include for each node (Checked, SelectedIndex...)."),
                new("visible_only", "boolean", "Leave out hidden controls (default false)."),
            ]),
        new("audit", McpToolScope.Application, false,
            "An accessibility audit (WCAG 2.2 AA): interactive controls without an accessible name, text with too little contrast in the current theme, pointer targets under 24 px too close to others, controls the keyboard cannot reach, images without a text alternative. Each issue: rule, severity, target, path, message.",
            [
                Target("The root: a form or control (default: every visible form)."),
                new("rules", "string[]", "Only these rules: missing_name, low_contrast, small_target, not_keyboard_reachable, image_without_text."),
                new("min_contrast", "number", "The contrast normal text needs (default 4.5; 7 for AAA)."),
            ], ["a11y", "accessibility"]),
        new("find", McpToolScope.Application, false,
            "Finds controls by selector: Name, type:ClassName, text, a path Form/panel/control, or #id. Returns their ids and summaries.",
            [new("selector", "string", "What to find.", Required: true, Positional: true), new("all", "boolean", "Every match, not only the first.")]),
        new("props_list", McpToolScope.Application, false,
            "The public properties of a control (or form, item): name, type, value, writable.",
            [Target(required: true)], ["props"]),
        new("props_get", McpToolScope.Application, false,
            "Reads properties by path: Text, Enabled, Rows.0.Cells.1.Value, Items.Count, SelectedNode.Text...",
            [Target(required: true), new("path", "string", "A property path.", Positional: true), new("paths", "string[]", "Several property paths.")], ["get"]),
        new("data", McpToolScope.Application, false,
            "The content of a control in one call, as the user sees it, a page at a time: data the application published ([AutomationData], IAutomationData), or the control's own: grids, lists, trees, tabs, menus and tool strips, property grids, dates, values, and the Modern controls (cards, boards, chips, steps, timelines, charts, calendars, Gantt, scheduler, org chart, map, diff, KPIs, gauges, command palette, query builder, drop zone, media player); else the list behind a DataSource. Columns, rows, the control's details (current item, selection...), count and paging.",
            [
                Target(required: true),
                new("offset", "integer", "The first row (default 0)."),
                new("limit", "integer", "How many rows (default 100, at most 1000)."),
                new("columns", "string[]", "Only these columns: names, header texts or indexes (default: the visible ones)."),
                new("values", "boolean", "Grids and data sources: also the underlying values (in \"values\"), not only the displayed text."),
                new("depth", "integer", "TreeView: how deep (default 3)."),
                new("source", "string", "Data the control published ([AutomationData] properties, IAutomationData): which one (default: the first; the answer lists them)."),
            ], ["read", "rows"]),
        new("props_set", McpToolScope.Application, true,
            "Sets a property by path. The value is converted to the property's type (TypeConverter, invariant culture): \"Red\", \"10, 20\", true, 42, an enum name.",
            [Target(required: true), new("path", "string", "A property path.", Required: true, Positional: true), new("value", "any", "The value.", Required: true, Positional: true)], ["set"]),
        new("actions", McpToolScope.Application, false,
            "What a control can do: its built-in actions (by kind: select_cell, sort, edit_cell, click_cell in a grid; select_items, check, click_item in lists; click_node in a tree; click_tab...), the actions the application published ([AutomationAction] methods, IAutomationActions), each with the JSON schema of its arguments; and whether other public methods may be called.",
            [Target(required: true)]),
        new("invoke", McpToolScope.Application, true,
            "Runs an action of a control (actions lists them): click, double_click, right_click (real input), select (value: index or text; TreeView: 2/0/1), expand, collapse, focus, close, menu (value: File > Open), the actions of its kind (select_cell, edit_cell, click_cell, sort, select_items, check, click_item, click_node, click_tab, type...) with their arguments, a published action, or a public method (args).",
            [
                Target(),
                new("action", "string", "The action, or the name of a public method.", Required: true, Positional: true),
                new("value", "any", "The first argument of the action (select, menu, expand...).", Positional: true),
                new("arguments", "object", "The named arguments of the action: {\"row\": 3, \"column\": \"Customer\"}."),
                new("args", "object[]", "Arguments of a public method, in order."),
            ]),
        new("mouse", McpToolScope.Application, true,
            "Mouse input, delivered like real input on every backend: move, down, up, click, double_click, wheel, drag. x/y are client coordinates of the target (negative: from the right or bottom edge; default: its middle), or screen coordinates with screen=true.",
            [
                new("action", "string", "What to do.", Required: true, Positional: true, Values: ["move", "down", "up", "click", "double_click", "wheel", "drag"]),
                Target(),
                new("x", "integer", "X (logical units)."),
                new("y", "integer", "Y (logical units)."),
                new("screen", "boolean", "x and y are screen coordinates."),
                new("button", "string", "The button (default left).", Values: ["left", "right", "middle", "x1", "x2"]),
                new("modifiers", "string", "Keys held meanwhile: Control, Shift, Alt (Control+Shift)."),
                new("delta", "integer", "wheel: vertical amount (120 = one notch up, -120 down; default -120)."),
                new("delta_x", "integer", "wheel: horizontal amount."),
                new("to_target", "string", "drag: where to (a control: its middle, or to_x/to_y in it)."),
                new("to_x", "integer", "drag: end X."),
                new("to_y", "integer", "drag: end Y."),
                new("steps", "integer", "drag: moves on the way (default 8)."),
            ]),
        new("keyboard", McpToolScope.Application, true,
            "Keyboard input to the focused control, delivered like real input: keys (\"Control+S\", \"Enter\", a sequence \"Control+A Delete\"), text to type, or a key down/up held across calls.",
            [
                new("keys", "string", "Keys by System.Windows.Forms.Keys names, with modifiers joined by +; several separated by spaces.", Positional: true),
                new("text", "string", "Text to type (key and text events per character)."),
                new("action", "string", "press (default), down, up.", Values: ["press", "down", "up"]),
                Target("Focus this control first."),
            ], ["keys", "key"]),
        new("screenshot", McpToolScope.Application, false,
            "A PNG picture: all visible windows, one window, or one control (cropped). Source 'surface' (what WinForms-NT painted, every backend, no display needed) or 'screen' (read back from the display: X11, Win32, Wayland).",
            [
                Target("A form, window or control (default: all visible windows)."),
                new("source", "string", "surface (default) or screen.", Values: ["surface", "screen"]),
                new("max_size", "integer", "Scale the picture down to at most this many pixels wide or high."),
                new("path", "string", "Also save it to this file (the picture is then not returned, only its size)."),
            ], ["shot"]),
        new("display", McpToolScope.Application, true,
            "Virtual displays and DPI. Headless: screens (bounds, scale, primary), the scale of the windows and the size of the screen, at run time. Every backend: theme and color mode.",
            [
                new("screens", "object[]", "Headless: the screens, each {x, y, width, height, scale, primary}."),
                new("scale", "number", "Headless: the device scale of every window (a DPI change, as when moved to another monitor)."),
                new("width", "integer", "Headless: the width of the primary screen."),
                new("height", "integer", "Headless: the height of the primary screen."),
                new("theme", "string", "A WinForms-NT theme."),
                new("color_mode", "string", "light, dark or system.", Values: ["light", "dark", "system"]),
            ]),
        new("exceptions", McpToolScope.Application, false,
            "Exceptions of the application: on the UI thread (Application.ThreadException), unhandled, unobserved tasks; with their stacks. Also after the process died (a crash record).",
            [new("since", "integer", "Only those after this sequence number."), new("clear", "boolean", "Forget them after reading.")], ["errors"]),
        new("logs", McpToolScope.Application, false,
            "The recent console and trace output of the application.",
            [new("lines", "integer", "How many lines (default 200)."), new("clear", "boolean", "Forget them after reading.")]),
        new("wait", McpToolScope.Application, false,
            "Waits for a condition: ready (a form shown and idle), idle (nothing queued or to paint), form / no_form (by name, class or title), property (target.path == value), exit.",
            [
                new("for", "string", "The condition.", Required: true, Positional: true, Values: ["ready", "idle", "form", "no_form", "property", "exit"]),
                Target(),
                new("path", "string", "property: the path."),
                new("value", "any", "property: the value (compared as text, invariant culture)."),
                s_timeout,
            ]),
        new("run", McpToolScope.Application, true,
            "Runs a sequence on the UI thread, waiting for idle between steps: steps (each {tool, args}) or a script in the winforms-nt script language (click OK, set nameBox Text, expect grid Rows.Count 12, shot $OUT/a.png...). Returns a result per step.",
            [
                new("steps", "object[]", "The steps: {\"tool\": \"invoke\", \"args\": {...}}."),
                new("script", "string", "A script, one command per line (docs/RUNNER.md, Scripts)."),
                new("stop_on_error", "boolean", "Stop at the first failed step (default false)."),
            ]),
    ];

    public static McpTool? Find(string name)
    {
        string normalized = name.Replace('-', '_');
        return Tools.FirstOrDefault(t => t.Name == normalized)
            ?? Tools.FirstOrDefault(t => t.Aliases?.Contains(name, StringComparer.OrdinalIgnoreCase) == true);
    }
}
