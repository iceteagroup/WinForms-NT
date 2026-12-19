// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The application's tools (docs/MCP.md, "Tools"; the table is <see cref="McpCatalog"/>). <see cref="CallAsync"/> is
///  the entry point of a call from the pipe, the bridge or a script; the work runs on the UI thread.
/// </summary>
internal static class McpTools
{
    /// <summary>Runs a tool and returns its result; new exceptions of the application are added to it.</summary>
    internal static Task<JsonObject> CallAsync(string name, JsonObject args, string client = "in-process")
        => McpHooks.RunAsync(McpCatalog.Find(name)?.Name ?? name, args, client, a => CallCoreAsync(name, a));

    private static async Task<JsonObject> CallCoreAsync(string name, JsonObject args)
    {
        McpTool tool = McpCatalog.Find(name) ?? throw new McpToolException($"unknown tool '{name}'", McpWire.MethodNotFound);
        if (tool.Scope != McpToolScope.Application)
        {
            throw new McpToolException($"'{tool.Name}' is a tool of winforms-nt mcp, not of the application", McpWire.MethodNotFound);
        }

        if (tool.Changes && McpAgent.ReadOnly)
        {
            throw new McpToolException($"the application is read-only (WINFORMS_NT_MCP_READONLY): '{tool.Name}' is not allowed", McpWire.ReadOnly);
        }

        int before = McpDiagnostics.Sequence;

        // What an action changes on screen is part of its answer: a dialog shown with ShowDialogAsync (no nested loop,
        // so not "modal"), a message box, a toast or an overlay added to a form, a window that closed.
        Dictionary<object, bool>? shown = tool.Changes && tool.Name is not ("run" or "display")
            ? await McpUi.RunAsync(McpEngine.Snapshot).ConfigureAwait(false)
            : null;
        JsonObject result = tool.Name switch
        {
            "wait" => await WaitAsync(args).ConfigureAwait(false),
            "run" => await McpScript.RunToolAsync(args).ConfigureAwait(false),
            "exceptions" => new JsonObject { ["exceptions"] = McpDiagnostics.Exceptions(Int(args, "since") ?? 0, Bool(args, "clear") ?? false) },
            "logs" => new JsonObject { ["lines"] = McpDiagnostics.Lines(Int(args, "lines") ?? 200, Bool(args, "clear") ?? false) },
            // Any tool may open a modal dialog (a click, a key, a property whose setter shows a message box): the call
            // answers when it returns or when the dialog's loop runs, and the next calls address the dialog.
            _ => await McpUi.RunActionAsync(() => Run(tool.Name, args)).ConfigureAwait(false),
        };

        if (shown is not null)
        {
            if (result["modal"] is null)
            {
                // Let what the action started settle in (a dialog shown after an await, a layout).
                await McpUi.WaitIdleAsync(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(50)).ConfigureAwait(false);
            }

            Dictionary<object, bool> now = await McpUi.RunAsync(McpEngine.Snapshot).ConfigureAwait(false);
            await McpUi.RunAsync(() =>
            {
                McpEngine.DescribeChanges(shown, now, result);
                return 0;
            }).ConfigureAwait(false);
        }

        if (tool.Name != "exceptions" && McpDiagnostics.Sequence > before)
        {
            result["new_exceptions"] = McpDiagnostics.Exceptions(before);
        }

        return result;
    }

    /// <summary>A tool that runs at once on the UI thread (all but wait, run, exceptions and logs).</summary>
    internal static JsonObject Run(string name, JsonObject args)
    {
        try
        {
            return name switch
            {
                "app_info" => AppInfo(),
                "windows_list" => WindowsList(),
                "tree" => Tree(args),
                "audit" => Audit(args),
                "find" => FindTool(args),
                "props_list" => new JsonObject { ["target"] = McpEngine.Describe(Target(args)!), ["properties"] = McpEngine.ListProperties(Target(args)!) },
                "props_get" => PropsGet(args),
                "data" => McpData.Read(Target(args)!, args),
                "actions" => McpActions.List(Target(args)!),
                "props_set" => PropsSet(args),
                "invoke" => Invoke(args),
                "mouse" => Mouse(args),
                "keyboard" => Keyboard(args),
                "screenshot" => Screenshot(args),
                "display" => Display(args),
                _ => throw new McpToolException($"'{name}' does not run on the UI thread directly", McpWire.MethodNotFound),
            };
        }
        catch (McpToolException)
        {
            throw;
        }
        catch (NTAutomationException ex)
        {
            // The action or the data could not be done (a row out of range): the reason, not an exception of the application.
            throw new McpToolException(ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // An exception of the application's own code (an event handler run by the input or the action): recorded,
            // and reported as the reason the tool failed.
            Exception cause = ex is TargetInvocationException { InnerException: { } inner } ? inner : ex;
            McpDiagnostics.Record(cause, "tool:" + name);
            throw new McpToolException($"{cause.GetType().Name}: {cause.Message}");
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Arguments
    // ---------------------------------------------------------------------------------------------------------

    internal static string? Str(JsonObject args, string name) => args[name] switch
    {
        null => null,
        JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>(),
        JsonNode node => node.ToJsonString(),
    };

    internal static int? Int(JsonObject args, string name) => args[name] switch
    {
        null => null,
        JsonValue value when value.GetValueKind() == JsonValueKind.Number => (int)McpWire.Number(value),
        JsonValue value when value.GetValueKind() == JsonValueKind.String && int.TryParse(value.GetValue<string>(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
        _ => throw new McpToolException($"'{name}' must be a number"),
    };

    internal static double? Number(JsonObject args, string name) => args[name] switch
    {
        null => null,
        JsonValue value when value.GetValueKind() == JsonValueKind.Number => McpWire.Number(value),
        JsonValue value when value.GetValueKind() == JsonValueKind.String && double.TryParse(value.GetValue<string>(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) => parsed,
        _ => throw new McpToolException($"'{name}' must be a number"),
    };

    internal static bool? Bool(JsonObject args, string name) => args[name] switch
    {
        null => null,
        JsonValue value when value.GetValueKind() is JsonValueKind.True or JsonValueKind.False => value.GetValue<bool>(),
        JsonValue value when value.GetValueKind() == JsonValueKind.String => value.GetValue<string>() is "true" or "1" or "yes",
        _ => throw new McpToolException($"'{name}' must be true or false"),
    };

    private static object? Target(JsonObject args, bool required = true)
    {
        string? spec = Str(args, "target");
        if (string.IsNullOrWhiteSpace(spec))
        {
            return required ? throw new McpToolException("a target is needed") : null;
        }

        return McpEngine.Find(spec);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Inspection
    // ---------------------------------------------------------------------------------------------------------

    private static JsonObject AppInfo()
    {
        IPlatform platform = NTPlatform.Current;
        var screens = new JsonArray();
        foreach (PlatformScreen screen in platform.GetScreens())
        {
            screens.Add(new JsonObject
            {
                ["name"] = screen.DeviceName,
                ["bounds"] = McpEngine.Bounds(screen.Bounds),
                ["working_area"] = McpEngine.Bounds(screen.WorkingArea),
                ["primary"] = screen.Primary,
                ["scale"] = screen.Scale,
            });
        }

        return new JsonObject
        {
            ["name"] = McpAgent.Name,
            ["id"] = McpAgent.Id,
            ["pid"] = Environment.ProcessId,
            ["platform"] = platform.Name,
            ["readonly"] = McpAgent.ReadOnly,
            ["screens"] = screens,
            ["window_scale"] = McpEngine.Windows().FirstOrDefault()?.Window.Scale,
            ["theme"] = NTTheme.Current.Name,
            ["dark"] = Application.IsDarkModeEnabled,
            ["culture"] = CultureInfo.CurrentCulture.Name,
            ["ui_culture"] = CultureInfo.CurrentUICulture.Name,
            ["forms"] = new JsonArray(McpEngine.Forms().Select(f => (JsonNode)FormSummary(f)).ToArray()),
            ["active_form"] = Form.ActiveForm is { } active ? McpEngine.Describe(active) : null,
            ["idle"] = McpUi.IsIdle(),
            ["executable"] = Environment.ProcessPath,
            ["entry_assembly"] = Assembly.GetEntryAssembly()?.Location,
            ["runtime"] = Environment.Version.ToString(),
            ["os"] = RuntimeInformation.OSDescription,
        };
    }

    private static JsonObject FormSummary(Form form)
    {
        JsonObject node = McpEngine.Describe(form);
        node["visible"] = form.Visible;
        node["modal"] = form.Modal;
        node["bounds"] = McpEngine.Bounds(form.Bounds);
        node["state"] = form.WindowState.ToString();
        return node;
    }

    private static JsonObject WindowsList()
    {
        var windows = new JsonArray();
        List<NTTopLevelWindow> all = McpEngine.Windows();
        for (int i = 0; i < all.Count; i++)
        {
            NTTopLevelWindow window = all[i];
            Control root = window.Root;
            JsonObject node = McpEngine.DescribeWindow(root);
            node["title"] = window.Window.Title;
            node["bounds"] = McpEngine.Bounds(window.Window.Bounds);
            node["scale"] = window.Window.Scale;
            node["active"] = window.IsActive;
            node["z"] = i;
            if (root is Form form)
            {
                node["modal"] = form.Modal;
                node["state"] = form.WindowState.ToString();
                if (form.Owner is { } owner)
                {
                    node["owner"] = McpEngine.IdOf(owner);
                }

                if (form.MdiParent is { } parent)
                {
                    node["mdi_parent"] = McpEngine.IdOf(parent);
                }
            }

            windows.Add(node);
        }

        return new JsonObject { ["windows"] = windows };
    }

    private static JsonObject Audit(JsonObject args)
    {
        object? root = Target(args, required: false);
        IEnumerable<Control> roots = root switch
        {
            null => McpEngine.Forms().Where(f => f.Visible).Reverse(),
            Control control => [control],
            _ => throw new McpToolException("audit: the target must be a form or a control"),
        };
        HashSet<AccessibilityRule> rules = [.. (AccessibilityRule[])Enum.GetValues(typeof(AccessibilityRule))];
        if (args["rules"] is JsonArray list)
        {
            rules.Clear();
            foreach (JsonNode? item in list)
            {
                string name = (item?.GetValue<string>() ?? string.Empty).Replace("_", string.Empty, StringComparison.Ordinal);
                if (!Enum.TryParse(name, ignoreCase: true, out AccessibilityRule rule))
                    throw new McpToolException($"audit: unknown rule '{item}'");
                rules.Add(rule);
            }
        }

        AccessibilityAuditOptions options = new() { Rules = rules, MinimumContrast = (float?)Number(args, "min_contrast") ?? 4.5f };
        JsonArray issues = [];
        int errors = 0;
        foreach (Control r in roots)
        {
            foreach (AccessibilityIssue issue in AccessibilityAudit.Run(r, options))
            {
                errors += issue.Severity == AccessibilitySeverity.Error ? 1 : 0;
                issues.Add(new JsonObject
                {
                    ["rule"] = SnakeCase(issue.Rule.ToString()),
                    ["severity"] = issue.Severity == AccessibilitySeverity.Error ? "error" : "warning",
                    ["target"] = McpEngine.Describe(issue.Element),
                    ["path"] = issue.Path,
                    ["message"] = issue.Message,
                });
            }
        }

        return new JsonObject { ["errors"] = errors, ["warnings"] = issues.Count - errors, ["issues"] = issues };

        static string SnakeCase(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));
    }

    private static JsonObject Tree(JsonObject args)
    {
        int depth = Int(args, "depth") ?? 12;
        bool visibleOnly = Bool(args, "visible_only") ?? false;
        string[] extra = args["properties"] is JsonArray list ? [.. list.Select(p => p?.GetValue<string>() ?? "")] : [];
        object? root = Target(args, required: false);
        IEnumerable<object> roots = root is null ? McpEngine.Forms().Where(f => f.Visible).Reverse().Cast<object>() : [root];
        return new JsonObject { ["tree"] = new JsonArray(roots.Select(r => (JsonNode?)Node(r, depth)).ToArray()) };

        JsonObject Node(object target, int remaining)
        {
            JsonObject node = McpEngine.Describe(target);
            switch (target)
            {
                case Control control:
                    node["bounds"] = McpEngine.Bounds(McpEngine.ScreenBounds(control));
                    node["visible"] = control.Visible;
                    node["enabled"] = control.Enabled;
                    if (control.Focused)
                    {
                        node["focused"] = true;
                    }

                    if (control.AccessibleRole != AccessibleRole.Default || control.AccessibleName is not null)
                    {
                        node["role"] = control.AccessibleRole.ToString();
                        node["accessible_name"] = control.AccessibleName;
                    }

                    break;
                case ToolStripItem item:
                    node["bounds"] = McpEngine.Bounds(McpEngine.ScreenBounds(item));
                    node["visible"] = item.Visible;
                    node["enabled"] = item.Enabled;
                    if (item is ToolStripMenuItem { Checked: true } or ToolStripButton { Checked: true })
                    {
                        node["checked"] = true;
                    }

                    break;
            }

            if (McpActions.Publishes(target))
            {
                node["actions"] = "published";
            }

            if (McpData.Publishes(target))
            {
                node["data"] = "published";
            }

            foreach (string property in extra)
            {
                try
                {
                    node[property] = McpEngine.ToJson(McpEngine.GetProperty(target, property));
                }
                catch (McpToolException)
                {
                    // Not a property of this node.
                }
            }

            if (remaining > 0)
            {
                var children = new JsonArray();
                foreach (object child in McpEngine.Children(target))
                {
                    if (!visibleOnly || child is Control { Visible: true } || child is ToolStripItem { Visible: true })
                    {
                        children.Add(Node(child, remaining - 1));
                    }
                }

                if (children.Count > 0)
                {
                    node["children"] = children;
                }
            }
            else if (McpEngine.Children(target).Any())
            {
                node["children_omitted"] = true;
            }

            return node;
        }
    }

    private static JsonObject FindTool(JsonObject args)
    {
        string selector = Str(args, "selector") ?? throw new McpToolException("a selector is needed");
        List<object> found = McpEngine.FindAll(selector, firstOnly: !(Bool(args, "all") ?? false));
        var matches = new JsonArray();
        foreach (object target in found)
        {
            JsonObject node = McpEngine.Describe(target);
            node["bounds"] = McpEngine.Bounds(McpEngine.ScreenBounds(target));
            node["visible"] = target is Control control ? control.Visible : (target as ToolStripItem)?.Visible;
            if (McpEngine.WindowOf(target)?.Root is Form form)
            {
                node["form"] = McpEngine.IdOf(form);
            }

            matches.Add(node);
        }

        return new JsonObject { ["matches"] = matches, ["count"] = matches.Count };
    }

    private static JsonObject PropsGet(JsonObject args)
    {
        object target = Target(args)!;
        var paths = new List<string>();
        if (Str(args, "path") is { } path)
        {
            paths.Add(path);
        }

        if (args["paths"] is JsonArray list)
        {
            paths.AddRange(list.Select(p => p?.GetValue<string>() ?? "").Where(p => p.Length > 0));
        }

        if (paths.Count == 0)
        {
            paths.Add("Text");
        }

        var values = new JsonObject();
        foreach (string p in paths)
        {
            object? value = McpEngine.GetProperty(target, p);
            values[p] = new JsonObject { ["value"] = McpEngine.ToJson(value), ["text"] = McpEngine.Text(value), ["type"] = value?.GetType().Name };
        }

        return new JsonObject { ["target"] = McpEngine.Describe(target), ["values"] = values };
    }

    private static JsonObject PropsSet(JsonObject args)
    {
        object target = Target(args)!;
        string path = Str(args, "path") ?? throw new McpToolException("a property path is needed");
        if (!args.ContainsKey("value"))
        {
            throw new McpToolException("a value is needed");
        }

        McpEngine.SetProperty(target, path, args["value"]);
        object? now = McpEngine.GetProperty(target, path);
        return new JsonObject { ["target"] = McpEngine.Describe(target), ["path"] = path, ["value"] = McpEngine.ToJson(now) };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Actions and input
    // ---------------------------------------------------------------------------------------------------------

    private static JsonObject Invoke(JsonObject args)
    {
        string action = (Str(args, "action") ?? throw new McpToolException("an action is needed")).Trim();
        string? value = Str(args, "value");
        if (action.Equals("menu", StringComparison.OrdinalIgnoreCase))
        {
            McpEngine.Menu(value ?? Str(args, "target") ?? throw new McpToolException("menu needs the path of the item: File > Open"));
            return new JsonObject { ["done"] = action };
        }

        object target = Target(args) ?? throw new McpToolException("a target is needed");
        string name = action.ToLowerInvariant().Replace("-", "_", StringComparison.Ordinal);

        // Arguments in order name a method, also one whose name is an action's: TextBox.Select(1, 3), not an action.
        if (args["args"] is JsonArray arguments && !(args["arguments"] is JsonObject))
        {
            if (McpActions.TryRun(target, action, args, out JsonObject method))
            {
                return method;
            }

            return CallMethod(target, action, arguments);
        }

        // The actions published for the control, then its own (select_cell, click_item...), then the input below.
        if (McpActions.TryRun(target, action, args, out JsonObject done))
        {
            return done;
        }

        switch (name)
        {
            case "click":
                Click(target, doubleClick: false);
                break;
            case "double_click" or "doubleclick":
                Click(target, doubleClick: true);
                break;
            case "right_click":
                NTAutomationInput.Click(NTAutomationInput.At(target), MouseButtons.Right);
                break;
            case "perform_click":
                switch (target)
                {
                    case ToolStripItem item:
                        item.PerformClick();
                        break;
                    case IButtonControl button:
                        button.PerformClick();
                        break;
                    default:
                        throw new McpToolException($"{target.GetType().Name} has no PerformClick");
                }

                break;
            case "expand" or "collapse" when target is ToolStripDropDownItem dropDown:
                if (name == "expand")
                {
                    dropDown.ShowDropDown();
                }
                else
                {
                    dropDown.HideDropDown();
                }

                break;

            case "focus":
                if (target is not Control focusable || !focusable.Focus())
                {
                    throw new McpToolException("the target cannot take the focus (hidden, disabled, or not selectable)");
                }

                break;
            case "scroll_into_view":
                if (target is Control child && child.Parent is { } parent)
                {
                    for (Control? scroller = parent; scroller is not null; scroller = scroller.Parent)
                    {
                        if (scroller is ScrollableControl { AutoScroll: true } scrollable)
                        {
                            scrollable.ScrollControlIntoView(child);
                            break;
                        }
                    }
                }

                break;
            case "close":
                (target as Form ?? (target as Control)?.FindForm() ?? throw new McpToolException("the target is not on a form")).Close();
                break;
            case "default_action":
                switch (target)
                {
                    case Control control:
                        control.AccessibilityObject.DoDefaultAction();
                        break;
                    case ToolStripItem item:
                        item.AccessibilityObject.DoDefaultAction();
                        break;
                }

                break;
            default:
                return CallMethod(target, action, args["args"] as JsonArray);
        }

        return new JsonObject { ["done"] = action, ["target"] = McpEngine.Describe(target) };
    }

    /// <summary>
    ///  A click, as the scripts do it: a real press and release in the middle of a control (the click goes to whatever
    ///  is there); a tool strip item is clicked with PerformClick, one with a drop-down is opened.
    /// </summary>
    internal static void Click(object target, bool doubleClick)
    {
        switch (target)
        {
            case ToolStripDropDownItem { HasDropDownItems: true } dropDown when !doubleClick:
                dropDown.ShowDropDown();
                break;
            case ToolStripItem item when !doubleClick:
                item.PerformClick();
                break;
            case ToolStripItem:
            case Control { Visible: true, NTTopLevel: { IsDisposed: false, Window.Visible: true } }:
                NTAutomationInput.WindowPoint point = NTAutomationInput.At(target);
                if (doubleClick)
                {
                    NTAutomationInput.DoubleClick(point);
                }
                else
                {
                    NTAutomationInput.Click(point);
                }

                break;
            case IButtonControl and Control { CanSelect: false } hidden:
                // PerformClick would do nothing, and the call would report a click that did not happen.
                throw new McpToolException($"{hidden.GetType().Name} '{(hidden.Name.Length > 0 ? hidden.Name : hidden.Text)}' cannot be clicked: it is hidden or disabled (on a tab page that is not selected?)");
            case IButtonControl button:
                button.PerformClick();
                break;
            case Control control:
                typeof(Control).GetMethod("InvokeOnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [control, EventArgs.Empty]);
                break;
        }
    }

    /// <summary>A public instance method of the target, its arguments converted to the parameters' types.</summary>
    private static JsonObject CallMethod(object target, string name, JsonArray? arguments)
    {
        if (McpActions.PublishedOnly)
        {
            throw new McpToolException($"unknown action '{name}': only built-in and published actions are allowed here (actions lists them)");
        }

        int count = arguments?.Count ?? 0;
        MethodInfo[] candidates = [.. target.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && !m.IsGenericMethodDefinition && m.GetParameters().Length == count)];
        if (candidates.Length == 0)
        {
            throw new McpToolException($"unknown action '{name}' of {target.GetType().Name}: not a built-in or published action (actions lists them), nor a public method with {count} arguments");
        }

        McpToolException? last = null;
        foreach (MethodInfo method in candidates)
        {
            object?[] values;
            try
            {
                ParameterInfo[] parameters = method.GetParameters();
                values = new object?[count];
                for (int i = 0; i < count; i++)
                {
                    values[i] = McpEngine.ConvertTo(arguments![i], parameters[i].ParameterType);
                }
            }
            catch (McpToolException ex)
            {
                last = ex;
                continue;
            }

            object? result = method.Invoke(target, values);
            return new JsonObject { ["done"] = method.Name, ["target"] = McpEngine.Describe(target), ["result"] = McpEngine.ToJson(result) };
        }

        throw last!;
    }

    private static JsonObject Mouse(JsonObject args)
    {
        string action = (Str(args, "action") ?? "click").ToLowerInvariant().Replace("-", "_", StringComparison.Ordinal);
        MouseButtons button = NTAutomationInput.Button(Str(args, "button"));
        Keys modifiers = Str(args, "modifiers") is { Length: > 0 } names ? NTAutomationInput.ParseKeys(names + "+A") & Keys.Modifiers : Keys.None;
        int? x = Int(args, "x");
        int? y = Int(args, "y");
        NTAutomationInput.WindowPoint point = Bool(args, "screen") == true
            ? NTAutomationInput.AtScreen(new Point(x ?? throw new McpToolException("screen coordinates need x and y"), y ?? throw new McpToolException("screen coordinates need x and y")))
            : Target(args, required: false) is { } target
                ? NTAutomationInput.At(target, x, y)
                : NTAutomationInput.AtActiveWindow(x ?? throw new McpToolException("without a target, x and y are needed (window coordinates)"), y ?? throw new McpToolException("without a target, x and y are needed"));

        NTAutomationInput.WithModifiers(modifiers, () =>
        {
            switch (action)
            {
                case "move":
                    NTAutomationInput.Move(point);
                    break;
                case "down":
                    NTAutomationInput.Down(point, button);
                    break;
                case "up":
                    NTAutomationInput.Up(point, button);
                    break;
                case "click":
                    NTAutomationInput.Click(point, button);
                    break;
                case "double_click":
                    NTAutomationInput.DoubleClick(point, button);
                    break;
                case "wheel":
                    NTAutomationInput.Wheel(point, Int(args, "delta") ?? -120, Int(args, "delta_x") ?? 0);
                    break;
                case "drag":
                {
                    Point end;
                    if (Str(args, "to_target") is { Length: > 0 } toSpec)
                    {
                        end = NTAutomationInput.At(McpEngine.Find(toSpec), Int(args, "to_x"), Int(args, "to_y")).Screen;
                    }
                    else if (Int(args, "to_x") is int toX && Int(args, "to_y") is int toY)
                    {
                        // In the coordinates of the start: the target's client area, the screen, or the window.
                        end = Bool(args, "screen") == true
                            ? new Point(toX, toY)
                            : Target(args, required: false) is { } origin ? NTAutomationInput.At(origin, toX, toY).Screen
                            : new NTAutomationInput.WindowPoint(point.Window, new Point(toX, toY)).Screen;
                    }
                    else
                    {
                        throw new McpToolException("drag needs to_target, or to_x and to_y");
                    }

                    NTAutomationInput.Drag(point, end, button, Int(args, "steps") ?? 8);
                    break;
                }

                default:
                    throw new McpToolException($"unknown mouse action '{action}'");
            }
        });

        return new JsonObject
        {
            ["done"] = action,
            ["window"] = McpEngine.IdOf(point.Window.Root),
            ["at"] = new JsonObject { ["x"] = point.Location.X, ["y"] = point.Location.Y },
            ["screen"] = new JsonObject { ["x"] = point.Screen.X, ["y"] = point.Screen.Y },
        };
    }

    private static JsonObject Keyboard(JsonObject args)
    {
        if (Target(args, required: false) is { } target)
        {
            if (target is not Control control || !control.Focus())
            {
                throw new McpToolException("the target cannot take the focus");
            }
        }

        NTTopLevelWindow window = NTAutomationInput.ActiveWindow();
        string action = (Str(args, "action") ?? "press").ToLowerInvariant();
        var done = new JsonArray();
        if (Str(args, "keys") is { Length: > 0 } sequence)
        {
            foreach (string part in sequence.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                Keys keys = NTAutomationInput.ParseKeys(part);
                switch (action)
                {
                    case "down":
                        NTAutomationInput.KeyDown(window, keys);
                        break;
                    case "up":
                        NTAutomationInput.KeyUp(window, keys);
                        break;
                    default:
                        NTAutomationInput.Press(window, keys);
                        break;
                }

                done.Add(keys.ToString());
                if (window.IsDisposed)
                {
                    break;
                }

                // A key that opened a dialog or moved the focus to another window: the next goes there.
                window = NTAutomationInput.ActiveWindow();
            }
        }

        if (Str(args, "text") is { Length: > 0 } text)
        {
            NTAutomationInput.Type(window, text);
            done.Add(text);
        }

        if (done.Count == 0)
        {
            throw new McpToolException("keyboard needs keys or text");
        }

        // The focused control is at the end of the ActiveControl chain (a form's ActiveControl may be a user control).
        Control? focused = McpEngine.Forms().Select(f => Innermost(f.ActiveControl)).FirstOrDefault(c => c?.Focused == true);
        return new JsonObject { ["done"] = done, ["focused"] = focused is null ? null : McpEngine.Describe(focused) };

        static Control? Innermost(Control? control)
        {
            while (control is ContainerControl { ActiveControl: { } inner } && inner != control)
            {
                control = inner;
            }

            return control;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Pictures and displays
    // ---------------------------------------------------------------------------------------------------------

    private static JsonObject Screenshot(JsonObject args)
    {
        NTWindowManager.LayoutAndPaintAll();
        string source = Str(args, "source") ?? "surface";
        object? target = Target(args, required: false);
        Bitmap picture;
        if (source == "screen")
        {
            picture = McpEngine.CaptureScreen() ?? throw new McpToolException($"the {NTPlatform.Current.Name} backend cannot read the screen back: use source 'surface'");
        }
        else
        {
            picture = target is null ? McpEngine.CaptureSurfaces(out _) : McpEngine.CaptureTarget(target);
        }

        picture = McpEngine.Fit(picture, Int(args, "max_size") ?? 0);
        using (picture)
        {
            byte[] png = McpEngine.Png(picture);
            var result = new JsonObject { ["width"] = picture.Width, ["height"] = picture.Height, ["source"] = source };
            if (Str(args, "path") is { Length: > 0 } path)
            {
                string full = Path.GetFullPath(path);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, png);
                result["path"] = full;
            }
            else
            {
                result["image"] = new JsonObject { ["mime"] = "image/png", ["data"] = Convert.ToBase64String(png) };
            }

            return result;
        }
    }

    private static JsonObject Display(JsonObject args)
    {
        var changed = new JsonArray();
        HeadlessPlatform? headless = NTPlatform.Current as HeadlessPlatform;
        bool needsHeadless = args["screens"] is not null || args["scale"] is not null || args["width"] is not null || args["height"] is not null;
        if (needsHeadless && headless is null)
        {
            throw new McpToolException($"virtual screens and run-time DPI changes need the headless platform (this is {NTPlatform.Current.Name}); "
                + "on a display, start the application with a scale (apps_launch scale, WINFORMS_NT_SCALE)");
        }

        if (args["screens"] is JsonArray screens && headless is not null)
        {
            var list = new List<PlatformScreen>();
            for (int i = 0; i < screens.Count; i++)
            {
                JsonObject screen = screens[i] as JsonObject ?? throw new McpToolException("each screen is {x, y, width, height, scale, primary}");
                var bounds = new Rectangle(Int(screen, "x") ?? 0, Int(screen, "y") ?? 0,
                    Int(screen, "width") ?? throw new McpToolException("a screen needs a width"), Int(screen, "height") ?? throw new McpToolException("a screen needs a height"));
                list.Add(new PlatformScreen("HEADLESS" + (i + 1).ToString(CultureInfo.InvariantCulture), bounds, bounds,
                    Bool(screen, "primary") ?? i == 0, Scale: (float)(Number(screen, "scale") ?? 1)));
            }

            if (list.Count == 0)
            {
                throw new McpToolException("at least one screen is needed");
            }

            // The primary screen first, as the platform reports them.
            headless.Screens = [.. list.OrderByDescending(s => s.Primary)];
            Form.NTFitWindowsToScreen();
            changed.Add("screens");
        }

        if ((args["width"] is not null || args["height"] is not null) && headless is not null)
        {
            Rectangle primary = headless.Screens[0].Bounds;
            headless.ResizeSurface(new Size(Int(args, "width") ?? primary.Width, Int(args, "height") ?? primary.Height));
            changed.Add("size");
        }

        if (Number(args, "scale") is double scale && headless is not null)
        {
            if (scale is < 0.5 or > 8)
            {
                throw new McpToolException("the scale is between 0.5 and 8");
            }

            headless.WindowScale = (float)scale;
            foreach (HeadlessWindow window in headless.Windows)
            {
                window.SetScale((float)scale);
            }

            changed.Add("scale");
        }

        if (Str(args, "theme") is { Length: > 0 } theme)
        {
            Application.SetTheme(theme);
            changed.Add("theme");
        }

        if (Str(args, "color_mode") is { Length: > 0 } mode)
        {
            Application.SetColorMode(mode.ToLowerInvariant() switch
            {
                "light" => SystemColorMode.Classic,
                "dark" => SystemColorMode.Dark,
                "system" => SystemColorMode.System,
                _ => throw new McpToolException("color_mode is light, dark or system"),
            });
            changed.Add("color_mode");
        }

        JsonObject info = AppInfo();
        return new JsonObject { ["changed"] = changed, ["screens"] = info["screens"]?.DeepClone(), ["window_scale"] = info["window_scale"]?.DeepClone(), ["theme"] = info["theme"]?.DeepClone() };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Waiting
    // ---------------------------------------------------------------------------------------------------------

    private static async Task<JsonObject> WaitAsync(JsonObject args)
    {
        string condition = (Str(args, "for") ?? "ready").ToLowerInvariant();
        TimeSpan timeout = TimeSpan.FromMilliseconds(Int(args, "timeout") ?? 15000);
        var watch = Stopwatch.StartNew();
        string? spec = Str(args, "target");
        switch (condition)
        {
            case "idle":
                if (!await McpUi.WaitIdleAsync(timeout).ConfigureAwait(false))
                {
                    throw new McpToolException($"the UI was not idle within {timeout.TotalMilliseconds:0} ms");
                }

                break;
            case "ready":
                await McpUi.WaitForUIThreadAsync(timeout).ConfigureAwait(false);
                await Until(() => McpEngine.FirstVisibleForm() is not null, "no form was shown").ConfigureAwait(false);
                if (!await McpUi.WaitIdleAsync(timeout - watch.Elapsed).ConfigureAwait(false))
                {
                    throw new McpToolException($"a form is shown but the UI was not idle within {timeout.TotalMilliseconds:0} ms");
                }

                break;
            case "form":
                await Until(() => McpEngine.FindForm(spec ?? throw new McpToolException("form needs a target (its name, class or title)")) is { Visible: true },
                    $"no form '{spec}'").ConfigureAwait(false);
                break;
            case "no_form":
                await Until(() => McpEngine.FindForm(spec ?? throw new McpToolException("no_form needs a target")) is null, $"the form '{spec}' is still open").ConfigureAwait(false);
                break;
            case "property":
            {
                string path = Str(args, "path") ?? throw new McpToolException("property needs a path");
                string expected = args["value"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : args["value"]?.ToJsonString() ?? "";
                string actual = "";
                await UntilAsync(() =>
                {
                    try
                    {
                        actual = McpEngine.Text(McpEngine.GetProperty(McpEngine.Find(spec ?? throw new McpToolException("property needs a target")), path));
                    }
                    catch (McpToolException ex)
                    {
                        // The target may not exist yet (a form that is still to open).
                        actual = "(" + ex.Message + ")";
                    }

                    return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(actual, expected, StringComparison.Ordinal);
                }, () => $"{spec}.{path} is '{McpEngine.Shorten(actual, 120)}', expected '{expected}'").ConfigureAwait(false);
                break;
            }

            case "exit":
                throw new McpToolException("wait for exit is answered by winforms-nt mcp (the application cannot wait for its own end)");
            default:
                throw new McpToolException($"unknown condition '{condition}' (ready, idle, form, no_form, property, exit)");
        }

        return new JsonObject { ["condition"] = condition, ["elapsed_ms"] = watch.ElapsedMilliseconds };

        Task Until(Func<bool> check, string failure) => UntilAsync(check, () => failure);

        // The failure is described when it happens (the value a property had last).
        async Task UntilAsync(Func<bool> check, Func<string> failure)
        {
            while (true)
            {
                if (await McpUi.RunAsync(check, timeout).ConfigureAwait(false))
                {
                    return;
                }

                if (watch.Elapsed > timeout)
                {
                    throw new McpToolException($"{failure()} after {timeout.TotalMilliseconds:0} ms");
                }

                await Task.Delay(100).ConfigureAwait(false);
            }
        }
    }
}
