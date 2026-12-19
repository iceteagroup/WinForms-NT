// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Forms.Platform;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The shared engine (docs/MCP.md, "The shared engine"): finds controls, reads and writes properties, selects,
///  opens menus and takes pictures, for the MCP tools and for the scripts of winforms-nt (run --script, --do, --shot).
///  Everything here runs on the UI thread.
/// </summary>
internal static class McpEngine
{
    // ---------------------------------------------------------------------------------------------------------
    // Ids: stable for the life of the object, per process
    // ---------------------------------------------------------------------------------------------------------

    private static readonly ConditionalWeakTable<object, string> s_ids = new();
    private static readonly Dictionary<string, WeakReference<object>> s_objects = new(StringComparer.Ordinal);
    private static int s_nextId;

    internal static string IdOf(object target)
    {
        if (s_ids.TryGetValue(target, out string? id))
        {
            return id;
        }

        id = "c" + (++s_nextId).ToString(CultureInfo.InvariantCulture);
        s_ids.Add(target, id);
        s_objects[id] = new WeakReference<object>(target);
        if (s_objects.Count > 4096 && s_nextId % 1024 == 0)
        {
            foreach (string stale in s_objects.Where(p => !p.Value.TryGetTarget(out _)).Select(p => p.Key).ToList())
            {
                s_objects.Remove(stale);
            }
        }

        return id;
    }

    internal static object? FromId(string id)
        => s_objects.TryGetValue(id.TrimStart('#'), out WeakReference<object>? reference) && reference.TryGetTarget(out object? target) ? target : null;

    // ---------------------------------------------------------------------------------------------------------
    // Forms, windows and targets
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The open forms, the most recently opened (a dialog) first.</summary>
    internal static List<Form> Forms()
    {
        var forms = new List<Form>();
        foreach (Form form in Application.OpenForms)
        {
            if (!form.IsDisposed)
            {
                forms.Insert(0, form);
            }
        }

        return forms;
    }

    internal static Form? FirstVisibleForm() => Forms().LastOrDefault(f => f.Visible);

    internal static string Titles() => string.Join(", ", Forms().Select(f => $"{(f.Name.Length > 0 ? f.Name : f.GetType().Name)} \"{f.Text}\""));

    /// <summary>The modal form shown last, if any.</summary>
    internal static Form? ModalForm() => Forms().FirstOrDefault(f => f.Visible && f.Modal);

    internal static Form? FindForm(string spec)
        => Forms().FirstOrDefault(f => string.Equals(f.Name, spec, StringComparison.OrdinalIgnoreCase) || f.GetType().Name == spec)
            ?? Forms().FirstOrDefault(f => f.Text.Contains(spec, StringComparison.Ordinal));

    internal static string Plain(string? text) => (text ?? "").Replace("&", "", StringComparison.Ordinal).TrimEnd('.', ' ', ':');

    /// <summary>
    ///  A target (docs/RUNNER.md, Targets): #id; a form by Name or class; type:ClassName; a control or tool strip item
    ///  by Name, then by text without the mnemonic; a path Form/panel/control. Dialogs first.
    /// </summary>
    internal static object Find(string spec)
        => FindAll(spec, firstOnly: true).FirstOrDefault() ?? throw new McpToolException(NotFound(spec));

    internal static string NotFound(string spec) => spec.StartsWith("type:", StringComparison.Ordinal)
        ? $"no control of type '{spec[5..]}' in {Titles()}"
        : spec.StartsWith('#') ? $"no object {spec} (ids come from tree, find and windows_list; it may have been disposed)"
        : $"nothing is named or labelled '{spec}' in {Titles()}";

    internal static List<object> FindAll(string spec, bool firstOnly = false)
    {
        var found = new List<object>();
        spec = spec.Trim();
        if (spec.Length == 0)
        {
            return found;
        }

        if (spec.StartsWith('#'))
        {
            if (FromId(spec) is { } byId)
            {
                found.Add(byId);
            }

            return found;
        }

        if (FindForm(spec) is { } namedForm && (namedForm.Name.Equals(spec, StringComparison.OrdinalIgnoreCase) || namedForm.GetType().Name == spec))
        {
            found.Add(namedForm);
            if (firstOnly)
            {
                return found;
            }
        }

        if (spec.Contains('/') && FindPath(spec, firstOnly) is { Count: > 0 } byPath)
        {
            found.AddRange(byPath.Where(p => !found.Contains(p)));
            return found;
        }

        // "type:TreeView": the controls of that type (or of a type derived from it).
        if (spec.StartsWith("type:", StringComparison.Ordinal))
        {
            string typeName = spec[5..];
            foreach (Form form in Forms())
            {
                // The form itself first: type:AboutDialog; then its controls and items, then its components (a CommandPalette).
                foreach (object candidate in Descendants(form).Prepend(form).Concat(FormComponents(form).Select(c => c.Component)))
                {
                    for (Type? type = candidate.GetType(); type is not null; type = type.BaseType)
                    {
                        if (type.Name == typeName || type.FullName == typeName)
                        {
                            found.Add(candidate);
                            if (firstOnly)
                            {
                                return found;
                            }

                            break;
                        }
                    }
                }
            }

            return found;
        }

        // By name, then by text; within each, what is shown before what is hidden (a hidden grid of the same name on a
        // page that is not selected must not win over the one on screen).
        foreach (bool byName in new[] { true, false })
        {
            List<object> matches = [.. Forms().SelectMany(Descendants).Where(c => Matches(c, spec, byName) && !found.Contains(c)).Distinct()];
            foreach (object candidate in matches.Where(IsShown).Concat(matches.Where(c => !IsShown(c))))
            {
                found.Add(candidate);
                if (firstOnly)
                {
                    return found;
                }
            }
        }

        // A component of a form (not a control: a CommandPalette, a timer) by the name of the field that holds it.
        foreach (Form form in Forms())
        {
            foreach ((object component, string field) in FormComponents(form))
            {
                if (field.Equals(spec, StringComparison.OrdinalIgnoreCase) && !found.Contains(component))
                {
                    found.Add(component);
                    if (firstOnly)
                    {
                        return found;
                    }
                }
            }
        }

        return found;
    }

    /// <summary>
    ///  The components a form holds in its fields that are neither controls nor tool strip items (a CommandPalette, an
    ///  ErrorProvider): an agent reaches them by the field's name, as the designer named them, or by type:.
    /// </summary>
    internal static IEnumerable<(object Component, string Field)> FormComponents(Form form)
    {
        for (Type? type = form.GetType(); type is not null && type != typeof(Form); type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (typeof(System.ComponentModel.IComponent).IsAssignableFrom(field.FieldType) || field.FieldType == typeof(object))
                {
                    if (field.GetValue(form) is System.ComponentModel.IComponent component and not Control and not ToolStripItem
                        and not System.ComponentModel.IContainer)
                    {
                        yield return (component, field.Name.TrimStart('_'));
                    }
                }
            }
        }
    }

    /// <summary>Whether a control or item is shown: visible itself and in every parent, on a window that is shown.</summary>
    internal static bool IsShown(object target) => target switch
    {
        Control control => control.Visible && control.NTTopLevel is { IsDisposed: false } window && window.Window.Visible,
        ToolStripItem item => item.Visible && (item.GetCurrentParent() ?? item.Owner) is { } strip && IsShown(strip),
        _ => false,
    };

    /// <summary>
    ///  What is on screen, to tell what an action changed: the top-level windows and the controls directly on them (a
    ///  toast or an overlay added to a form). On the UI thread.
    /// </summary>
    internal static Dictionary<object, bool> Snapshot()
    {
        // Each object, and whether it is a window (true) or a control on one (false).
        var shown = new Dictionary<object, bool>(ReferenceEqualityComparer.Instance);
        foreach (NTTopLevelWindow window in Windows())
        {
            shown[window.Root] = true;
            foreach (Control child in window.Root.Controls)
            {
                if (child.Visible)
                {
                    shown.TryAdd(child, false);
                }
            }
        }

        return shown;
    }

    /// <summary>What appeared and disappeared between two snapshots, as "opened"/"closed" windows and "added"/"removed" controls.</summary>
    internal static void DescribeChanges(Dictionary<object, bool> before, Dictionary<object, bool> after, JsonObject result)
    {
        JsonArray Describe(IEnumerable<KeyValuePair<object, bool>> items, bool windows) => new([.. items
            .Where(p => p.Value == windows)
            .Select(p => p.Key)
            .Select(o =>
            {
                if (windows && o is Control { IsDisposed: false } window)
                {
                    return (JsonNode)DescribeWindow(window);
                }

                JsonObject node = McpEngine.Describe(o);
                if (!windows && o is Control { IsDisposed: false } c)
                {
                    node["parent"] = c.Parent is { } parent ? IdOf(parent) : null;
                }

                return (JsonNode)node;
            })]);

        foreach ((string key, IEnumerable<KeyValuePair<object, bool>> items, bool windows) in new (string, IEnumerable<KeyValuePair<object, bool>>, bool)[]
        {
            ("opened", after.Where(p => !before.ContainsKey(p.Key)), true),
            ("closed", before.Where(p => !after.ContainsKey(p.Key)), true),
            ("added", after.Where(p => !before.ContainsKey(p.Key)), false),
            ("removed", before.Where(p => !after.ContainsKey(p.Key)), false),
        })
        {
            JsonArray list = Describe(items, windows);
            if (list.Count > 0)
            {
                result[key] = list;
            }
        }
    }

    private static bool Matches(object candidate, string spec, bool byName)
    {
        string? name = candidate is Control c ? c.Name : (candidate as ToolStripItem)?.Name;
        string? text = candidate is Control c2 ? c2.Text : (candidate as ToolStripItem)?.Text;
        return byName ? string.Equals(name, spec, StringComparison.OrdinalIgnoreCase) : Plain(text) == Plain(spec) && Plain(spec).Length > 0;
    }

    /// <summary>
    ///  "MainForm/tabs/nameBox": a form (or control), then at each step a descendant by name, then by text, or
    ///  type:ClassName ("tab-text/type:CheckBox"). The last step gives every match (or the first).
    /// </summary>
    private static List<object> FindPath(string spec, bool firstOnly)
    {
        string[] parts = spec.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        object? current = FindForm(parts[0]) is { } form && (form.Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase) || form.GetType().Name == parts[0])
            ? form
            : FindAll(parts[0], firstOnly: true).FirstOrDefault();
        if (current is null)
        {
            return [];
        }

        for (int i = 1; i < parts.Length; i++)
        {
            IEnumerable<object> scope = current switch
            {
                // A tool strip's own items too: Descendants has the items of the strips below a control only.
                ToolStrip strip => Items(strip.Items).Concat(Descendants(strip)),
                Control control => Descendants(control),
                ToolStripDropDownItem item => Items(item.DropDownItems),
                _ => [],
            };
            List<object> candidates = scope.ToList();
            List<object> matches = parts[i].StartsWith("type:", StringComparison.Ordinal)
                ? [.. candidates.Where(c => IsOfType(c, parts[i][5..]))]
                : candidates.Where(c => Matches(c, parts[i], byName: true)).ToList() is { Count: > 0 } named
                    ? named
                    : [.. candidates.Where(c => Matches(c, parts[i], byName: false))];
            if (matches.Count == 0)
            {
                return [];
            }

            if (i == parts.Length - 1)
            {
                return firstOnly ? [matches[0]] : matches;
            }

            current = matches[0];
        }

        return [current];
    }

    /// <summary>Whether an object's class, or a base class of it, has that name (or full name).</summary>
    private static bool IsOfType(object candidate, string typeName)
    {
        for (Type? type = candidate.GetType(); type is not null; type = type.BaseType)
        {
            if (type.Name == typeName || type.FullName == typeName)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The controls and tool strip items below a control, depth first.</summary>
    internal static IEnumerable<object> Descendants(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            if (child is ToolStrip strip)
            {
                foreach (object item in Items(strip.Items))
                {
                    yield return item;
                }
            }

            foreach (object descendant in Descendants(child))
            {
                yield return descendant;
            }
        }

        if (parent.ContextMenuStrip is { } contextMenu)
        {
            foreach (object item in Items(contextMenu.Items))
            {
                yield return item;
            }
        }
    }

    internal static IEnumerable<object> Items(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            yield return item;
            if (item is ToolStripDropDownItem dropDown && dropDown.HasDropDownItems)
            {
                foreach (object child in Items(dropDown.DropDownItems))
                {
                    yield return child;
                }
            }
        }
    }

    /// <summary>The direct children in the tree: controls, the items of a tool strip, the items of a drop-down item.</summary>
    internal static IEnumerable<object> Children(object node)
    {
        switch (node)
        {
            case ToolStrip strip:
                foreach (ToolStripItem item in strip.Items)
                {
                    yield return item;
                }

                foreach (Control control in strip.Controls)
                {
                    if (!strip.Items.Cast<ToolStripItem>().Any(i => i is ToolStripControlHost host && host.Control == control))
                    {
                        yield return control;
                    }
                }

                break;
            case Control control:
                foreach (Control child in control.Controls)
                {
                    yield return child;
                }

                break;
            case ToolStripDropDownItem { HasDropDownItems: true } dropDown:
                foreach (ToolStripItem item in dropDown.DropDownItems)
                {
                    yield return item;
                }

                break;
        }
    }

    /// <summary>A short description of an object: its id, type, name and text.</summary>
    internal static JsonObject Describe(object target)
    {
        var node = new JsonObject { ["id"] = IdOf(target), ["type"] = target.GetType().Name };
        switch (target)
        {
            case Control control:
                node["name"] = control.Name;
                node["text"] = Shorten(control.Text);
                break;
            case ToolStripItem item:
                node["name"] = item.Name;
                node["text"] = Shorten(item.Text);
                break;
        }

        return node;
    }

    /// <summary>
    ///  A window as an agent needs it to act on it: its description and kind, whether it is modal, and for a dialog its
    ///  buttons (which is the default, which cancels); for a message box also the caption, the message (painted, not a
    ///  control) and the icon. On the UI thread.
    /// </summary>
    internal static JsonObject DescribeWindow(Control root)
    {
        JsonObject node = Describe(root);
        node["kind"] = WindowKind(root);
        if (root is not Form form)
        {
            return node;
        }

        if (form.Modal)
        {
            node["modal"] = true;
        }

        IButtonControl? accept = form.AcceptButton;
        IButtonControl? cancel = form.CancelButton;
        JsonObject ButtonNode(Button button, DialogResult result)
        {
            JsonObject b = Describe(button);
            if (result != DialogResult.None)
            {
                b["result"] = result.ToString();
            }

            if (ReferenceEquals(button, accept))
            {
                b["default"] = true;
            }

            if (ReferenceEquals(button, cancel))
            {
                b["cancel"] = true;
            }

            return b;
        }

        if (form is NTMessageBoxForm box)
        {
            var buttons = new JsonArray([.. box.NTButtonResults.Select(b => (JsonNode)ButtonNode(b.Button, b.Result))]);
            foreach (Button extra in box.NTButtons.Except(box.NTButtonResults.Select(b => b.Button)))
            {
                buttons.Add(ButtonNode(extra, DialogResult.None));
            }

            node["message_box"] = new JsonObject
            {
                ["caption"] = box.Text,
                ["text"] = box.NTText,
                ["icon"] = IconName(box.NTIconForTests),
                ["buttons"] = buttons,
            };
            return node;
        }

        // Another dialog: its visible buttons (a few), the default and cancel ones marked.
        if (form.Modal || form.FormBorderStyle is FormBorderStyle.FixedDialog || accept is not null || cancel is not null)
        {
            List<Button> buttons = [.. Descendants(form).OfType<Button>().Where(b => IsShown(b)).Take(12)];
            if (buttons.Count > 0)
            {
                node["buttons"] = new JsonArray([.. buttons.Select(b => (JsonNode)ButtonNode(b, b.DialogResult))]);
            }
        }

        return node;
    }

    /// <summary>The icon of a message box by its usual name (MessageBoxIcon's names are aliases of each other).</summary>
    private static string IconName(MessageBoxIcon icon) => icon switch
    {
        MessageBoxIcon.Error => "Error",
        MessageBoxIcon.Question => "Question",
        MessageBoxIcon.Warning => "Warning",
        MessageBoxIcon.Information => "Information",
        _ => "None",
    };

    /// <summary>The bounds of a control or item on the screen (logical units).</summary>
    internal static Rectangle ScreenBounds(object target)
    {
        try
        {
            return target switch
            {
                Form form when form.TopLevel => form.Bounds,
                Control control when control.Parent is { } parent => parent.RectangleToScreen(control.Bounds),
                Control control => control.Bounds,
                ToolStripItem item when (item.GetCurrentParent() ?? item.Owner) is { } strip => strip.RectangleToScreen(item.Bounds),
                _ => Rectangle.Empty,
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return Rectangle.Empty;
        }
    }

    internal static string Shorten(string? text, int length = 200) => text is null ? "" : text.Length > length ? text[..length] + "..." : text;

    // ---------------------------------------------------------------------------------------------------------
    // Windows
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The top-level windows that are shown, in the order of the window manager (the last on top).</summary>
    internal static List<NTTopLevelWindow> Windows()
        => [.. NTWindowManager.Windows.Where(w => !w.IsDisposed && w.Window.Visible)];

    internal static string WindowKind(Control root) => root switch
    {
        Form form when form.Modal => "dialog",
        Form => "form",
        ToolStripDropDownMenu or ContextMenuStrip => "menu",
        ToolStripDropDown => "dropdown",
        _ when root.GetType().Name.Contains("ToolTip", StringComparison.Ordinal) => "tooltip",
        _ => "popup",
    };

    /// <summary>The top-level window of a control or tool strip item.</summary>
    internal static NTTopLevelWindow? WindowOf(object target) => target switch
    {
        Control control => control.NTTopLevel,
        ToolStripItem item => (item.GetCurrentParent() ?? item.Owner)?.NTTopLevel,
        _ => null,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Properties
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>"Rows.0.Cells.1.Value": properties, and numbers that index a list.</summary>
    internal static object? GetProperty(object target, string path)
    {
        object? value = target;
        foreach (string part in path.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (value is null)
            {
                return null;
            }

            value = Step(value, part);
        }

        return value;
    }

    private static object? Step(object value, string part)
    {
        if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) && value is IList list)
        {
            return index < list.Count ? list[index] : throw new McpToolException($"index {index} is out of range ({list.Count} items)");
        }

        PropertyInfo property = FindProperty(value.GetType(), part)
            ?? throw new McpToolException($"{value.GetType().Name} has no property '{part}'");
        try
        {
            return property.GetValue(value);
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            throw new McpToolException($"{value.GetType().Name}.{part}: {inner.GetType().Name}: {inner.Message}");
        }
    }

    private static PropertyInfo? FindProperty(Type type, string name)
    {
        // The most derived property of that name (a "new" property hides the base one), any case.
        for (Type? current = type; current is not null; current = current.BaseType)
        {
            PropertyInfo? property = current.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .FirstOrDefault(p => p.GetIndexParameters().Length == 0 && p.Name == name)
                ?? current.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(p => p.GetIndexParameters().Length == 0 && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (property is not null)
            {
                return property;
            }
        }

        return null;
    }

    /// <summary>Sets a property by path; a structure on the way (Location.X) is written back to its owner.</summary>
    internal static void SetProperty(object target, string path, JsonNode? value)
    {
        string[] parts = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            throw new McpToolException("no property was named");
        }

        SetPath(target, parts, 0, value);
    }

    private static object SetPath(object owner, string[] parts, int index, JsonNode? value)
    {
        string part = parts[index];
        bool last = index == parts.Length - 1;
        if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int position) && owner is IList list)
        {
            if (position >= list.Count)
            {
                throw new McpToolException($"index {position} is out of range ({list.Count} items)");
            }

            if (last)
            {
                Type itemType = list.GetType().GetProperty("Item", [typeof(int)])?.PropertyType ?? typeof(object);
                list[position] = ConvertTo(value, itemType);
            }
            else if (list[position] is { } item)
            {
                object updated = SetPath(item, parts, index + 1, value);
                if (item.GetType().IsValueType)
                {
                    list[position] = updated;
                }
            }

            return owner;
        }

        PropertyInfo property = FindProperty(owner.GetType(), part)
            ?? throw new McpToolException($"{owner.GetType().Name} has no property '{part}'");
        try
        {
            if (last)
            {
                if (!property.CanWrite || property.SetMethod?.IsPublic != true)
                {
                    throw new McpToolException($"{owner.GetType().Name}.{property.Name} cannot be set");
                }

                property.SetValue(owner, ConvertTo(value, property.PropertyType));
                return owner;
            }

            object child = property.GetValue(owner) ?? throw new McpToolException($"{owner.GetType().Name}.{property.Name} is null");
            object changed = SetPath(child, parts, index + 1, value);
            if (child.GetType().IsValueType)
            {
                if (!property.CanWrite)
                {
                    throw new McpToolException($"{owner.GetType().Name}.{property.Name} cannot be set");
                }

                property.SetValue(owner, changed);
            }

            return owner;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is { } inner)
        {
            throw new McpToolException($"{owner.GetType().Name}.{property.Name}: {inner.GetType().Name}: {inner.Message}");
        }
    }

    /// <summary>
    ///  Converts a JSON value to <paramref name="type"/>: text through the type's TypeConverter with the invariant
    ///  culture ("Red", "10, 20", "Bold"), numbers and booleans directly, an object to a structure by its properties
    ///  ({"x": 1, "y": 2}).
    /// </summary>
    internal static object? ConvertTo(JsonNode? value, Type type)
    {
        Type target = Nullable.GetUnderlyingType(type) ?? type;
        if (value is null)
        {
            return type.IsValueType && Nullable.GetUnderlyingType(type) is null ? throw new McpToolException($"{type.Name} cannot be null") : null;
        }

        try
        {
            switch (value)
            {
                case JsonValue scalar when scalar.GetValueKind() == JsonValueKind.String:
                    return ConvertText(scalar.GetValue<string>(), target);
                case JsonValue scalar when scalar.GetValueKind() is JsonValueKind.True or JsonValueKind.False:
                    return target == typeof(string) ? scalar.GetValue<bool>().ToString(CultureInfo.InvariantCulture) : Convert.ChangeType(scalar.GetValue<bool>(), target, CultureInfo.InvariantCulture);
                case JsonValue scalar when scalar.GetValueKind() == JsonValueKind.Number:
                    if (target.IsEnum)
                    {
                        return Enum.ToObject(target, (long)McpWire.Number(scalar));
                    }

                    if (target == typeof(object))
                    {
                        return McpWire.Number(scalar) is double d && d == Math.Floor(d) && Math.Abs(d) < int.MaxValue ? (object)(int)d : d;
                    }

                    return target == typeof(string)
                        ? scalar.ToJsonString()
                        : Convert.ChangeType(McpWire.Number(scalar), target, CultureInfo.InvariantCulture);
                case JsonObject structure when !target.IsPrimitive && target != typeof(string):
                {
                    object instance = Activator.CreateInstance(target) ?? throw new McpToolException($"{target.Name} cannot be created");
                    foreach ((string key, JsonNode? member) in structure)
                    {
                        PropertyInfo property = FindProperty(target, key) ?? throw new McpToolException($"{target.Name} has no property '{key}'");
                        property.SetValue(instance, ConvertTo(member, property.PropertyType));
                    }

                    return instance;
                }

                case JsonArray array when target.IsArray:
                {
                    Type element = target.GetElementType()!;
                    var result = Array.CreateInstance(element, array.Count);
                    for (int i = 0; i < array.Count; i++)
                    {
                        result.SetValue(ConvertTo(array[i], element), i);
                    }

                    return result;
                }

                default:
                    return ConvertText(value.ToJsonString(), target);
            }
        }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException or ArgumentException or NotSupportedException or MissingMethodException)
        {
            throw new McpToolException($"'{Shorten(value.ToJsonString(), 80)}' is not a {target.Name}: {ex.Message}");
        }
    }

    private static object? ConvertText(string text, Type type)
    {
        if (type == typeof(string) || type == typeof(object))
        {
            return text;
        }

        if (type.IsEnum)
        {
            // "Bold, Italic" or "Bold|Italic".
            return Enum.Parse(type, text.Replace('|', ','), ignoreCase: true);
        }

        TypeConverter converter = TypeDescriptor.GetConverter(type);
        if (converter.CanConvertFrom(typeof(string)))
        {
            return converter.ConvertFromInvariantString(text);
        }

        return Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
    }

    /// <summary>A value as text, as scripts compare it: Convert.ToString with the invariant culture.</summary>
    internal static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

    /// <summary>
    ///  A value as JSON: null, booleans, numbers and strings as they are, an enum by name, a list by its count (and its
    ///  first items), a control by its description, anything else as its text (TypeConverter, invariant culture).
    /// </summary>
    internal static JsonNode? ToJson(object? value, int depth = 0)
    {
        switch (value)
        {
            case null:
                return null;
            case string text:
                return Shorten(text, 4000);
            case bool flag:
                return flag;
            case Enum:
                return value.ToString();
            case byte or sbyte or short or ushort or int or uint or long or ulong:
                return JsonValue.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture));
            case float or double or decimal:
                return JsonValue.Create(Convert.ToDouble(value, CultureInfo.InvariantCulture));
            case Control or ToolStripItem:
                return Describe(value);
            case Point point:
                return new JsonObject { ["x"] = point.X, ["y"] = point.Y };
            case Size size:
                return new JsonObject { ["width"] = size.Width, ["height"] = size.Height };
            case Rectangle rectangle:
                return Bounds(rectangle);
            case System.Collections.IDictionary map:
            {
                var fields = new JsonObject();
                foreach (System.Collections.DictionaryEntry entry in map)
                {
                    fields[Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? ""] = depth > 6 ? Text(entry.Value) : ToJson(entry.Value, depth + 1);
                }

                return fields;
            }

            case Array or System.Collections.Generic.IReadOnlyList<object?> when depth > 0:
            {
                var items = new JsonArray();
                foreach (object? item in (IEnumerable)value)
                {
                    if (items.Count == 200)
                    {
                        break;
                    }

                    items.Add(depth > 6 ? Text(item) : ToJson(item, depth + 1));
                }

                return items;
            }

            case IList list when depth == 0:
            {
                var items = new JsonArray();
                for (int i = 0; i < Math.Min(list.Count, 20); i++)
                {
                    items.Add(ToJson(list[i], depth + 1));
                }

                return new JsonObject { ["count"] = list.Count, ["items"] = items };
            }
        }

        try
        {
            TypeConverter converter = TypeDescriptor.GetConverter(value.GetType());
            if (converter.CanConvertTo(typeof(string)) && converter.GetType() != typeof(TypeConverter))
            {
                return converter.ConvertToInvariantString(value);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
        }

        return Text(value);
    }

    internal static JsonObject Bounds(Rectangle rectangle)
        => new() { ["x"] = rectangle.X, ["y"] = rectangle.Y, ["width"] = rectangle.Width, ["height"] = rectangle.Height };

    /// <summary>The public properties of an object, with their values (getters that fail are reported, not thrown).</summary>
    internal static JsonArray ListProperties(object target)
    {
        var properties = new JsonArray();
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.GetIndexParameters().Length == 0 && p.GetMethod?.IsPublic == true)
            .GroupBy(p => p.Name).Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            var entry = new JsonObject
            {
                ["name"] = property.Name,
                ["type"] = property.PropertyType.Name,
                ["writable"] = property.CanWrite && property.SetMethod?.IsPublic == true,
            };
            if (property.GetCustomAttribute<ObsoleteAttribute>() is not null)
            {
                entry["obsolete"] = true;
            }

            try
            {
                entry["value"] = ToJson(property.GetValue(target));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                entry["error"] = (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).GetType().Name;
            }

            properties.Add(entry);
        }

        return properties;
    }

    // ---------------------------------------------------------------------------------------------------------
    // Actions
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  Selects an item, by index or text (a tree node by path, a grid row by index): the control's own action "select"
    ///  (its IAutomationActions, the *.Automation.cs files of WinForms-NT). The script command select uses it.
    /// </summary>
    internal static void Select(object target, string what)
    {
        if (target is not System.Windows.Forms.Automation.IAutomationActions actions
            || !actions.GetActions().Any(a => a.Name.Equals("select", StringComparison.OrdinalIgnoreCase)))
        {
            throw new McpToolException($"'select' does not know {target.GetType().Name}");
        }

        System.Windows.Forms.Automation.AutomationActionInfo info = actions.GetActions().First(a => a.Name.Equals("select", StringComparison.OrdinalIgnoreCase));
        Type type = info.Parameters[0].Type;
        object value = type != typeof(string) && int.TryParse(what, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? index : what;
        try
        {
            actions.Invoke("select", new Dictionary<string, object?> { [info.Parameters[0].Name] = value });
        }
        catch (NTAutomationException ex)
        {
            throw new McpToolException(ex.Message);
        }
    }

    /// <summary>A tree node by the path of child indexes from the roots (2/0/1), or by its text (or a path of texts).</summary>
    internal static TreeNode FindNode(TreeView tree, string what, bool expand)
    {
        try
        {
            return NTAutomation.FindNode(tree, what, expand);
        }
        catch (NTAutomationException ex)
        {
            throw new McpToolException(ex.Message);
        }
    }

    /// <summary>"File > Export > PDF": opens the menus of a form's MenuStrip by the texts of the items and clicks the last.</summary>
    internal static void Menu(string path)
    {
        string[] parts = path.Split('>').Select(p => p.Trim()).Where(p => p.Length > 0).ToArray();
        if (parts.Length == 0)
        {
            throw new McpToolException("no menu was named");
        }

        ToolStripItemCollection? items = null;
        foreach (Form form in Forms())
        {
            MenuStrip? strip = form.MainMenuStrip ?? Descendants(form).OfType<MenuStrip>().FirstOrDefault();
            if (strip is not null && strip.Items.Cast<ToolStripItem>().Any(i => Plain(i.Text) == Plain(parts[0])))
            {
                items = strip.Items;
                break;
            }
        }

        // An open context menu.
        items ??= NTWindowManager.Windows.Select(w => w.Root).OfType<ContextMenuStrip>()
            .FirstOrDefault(m => m.Visible && m.Items.Cast<ToolStripItem>().Any(i => Plain(i.Text) == Plain(parts[0])))?.Items;

        if (items is null)
        {
            throw new McpToolException($"no menu '{parts[0]}'");
        }

        for (int i = 0; i < parts.Length; i++)
        {
            ToolStripItem item = items.Cast<ToolStripItem>().FirstOrDefault(c => Plain(c.Text) == Plain(parts[i]))
                ?? throw new McpToolException($"no menu item '{parts[i]}'");
            if (i == parts.Length - 1 && item is not ToolStripDropDownItem { HasDropDownItems: true })
            {
                if (!item.Enabled)
                {
                    throw new McpToolException($"the menu item '{parts[i]}' is disabled");
                }

                item.PerformClick();
                return;
            }

            var dropDown = (ToolStripDropDownItem)item;
            dropDown.ShowDropDown();
            items = dropDown.DropDownItems;
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Pictures
    // ---------------------------------------------------------------------------------------------------------

    private static readonly Color s_desktop = Color.FromArgb(255, 58, 110, 165);

    /// <summary>
    ///  A picture of every visible window (forms, dialogs, open menus; not tooltips) composed from the surfaces
    ///  WinForms-NT painted, where they are, on a plain background: on every backend, with or without a display.
    /// </summary>
    internal static Bitmap CaptureSurfaces(out int windowCount)
    {
        NTTopLevelWindow[] windows = [.. Windows().Where(w => w.Surface is not null && WindowKind(w.Root) != "tooltip")];
        windowCount = windows.Length;
        if (windows.Length == 0)
        {
            throw new McpToolException("no window has presented anything");
        }

        float scale = windows[0].Window.Scale;
        Rectangle area = windows.Select(w => w.Window.Bounds).Aggregate(Rectangle.Union);
        area.Inflate(12, 12);
        var result = new Bitmap((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale), PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.Clear(s_desktop);
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        foreach (NTTopLevelWindow window in windows)
        {
            Bitmap surface = window.Surface!;
            Rectangle bounds = window.Window.Bounds;
            Point at = new((int)Math.Round((bounds.X - area.X) * scale), (int)Math.Round((bounds.Y - area.Y) * scale));
            float ratio = window.Window.Scale == 0 ? 1 : scale / window.Window.Scale;
            g.DrawImage(surface, new Rectangle(at, new Size((int)(surface.Width * ratio), (int)(surface.Height * ratio))), new Rectangle(Point.Empty, surface.Size), GraphicsUnit.Pixel);
        }

        return result;
    }

    /// <summary>The surface of one window, or the part of it a control or item covers.</summary>
    internal static Bitmap CaptureTarget(object target)
    {
        NTTopLevelWindow window = WindowOf(target) ?? throw new McpToolException($"{Describe(target)["type"]} is not on a window that is shown");
        Bitmap surface = window.Surface ?? throw new McpToolException("the window has not presented anything yet");
        float scale = window.Window.Scale == 0 ? 1 : window.Window.Scale;
        Rectangle logical;
        switch (target)
        {
            case Control control when control == window.Root:
                return new Bitmap(surface);
            case Control control:
                logical = new Rectangle(control.NTWindowOriginOnSurface, control.Size);
                break;
            case ToolStripItem item when (item.GetCurrentParent() ?? item.Owner) is { } strip:
                Point origin = strip.NTWindowOriginOnSurface;
                logical = new Rectangle(origin.X + item.Bounds.X, origin.Y + item.Bounds.Y, item.Bounds.Width, item.Bounds.Height);
                break;
            default:
                throw new McpToolException("nothing to take a picture of");
        }

        var pixels = Rectangle.Intersect(
            new Rectangle((int)Math.Floor(logical.X * scale), (int)Math.Floor(logical.Y * scale), (int)Math.Ceiling(logical.Width * scale), (int)Math.Ceiling(logical.Height * scale)),
            new Rectangle(Point.Empty, surface.Size));
        if (pixels.Width <= 0 || pixels.Height <= 0)
        {
            throw new McpToolException("the control is outside its window (or has no size)");
        }

        var result = new Bitmap(pixels.Width, pixels.Height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(result);
        g.DrawImage(surface, new Rectangle(Point.Empty, pixels.Size), pixels, GraphicsUnit.Pixel);
        return result;
    }

    /// <summary>
    ///  What the display shows over the visible forms (X11, Win32, Wayland), or <see langword="null"/>: their visible
    ///  frames, without the invisible resize margin their bounds include (it showed what is behind the window, as padding).
    /// </summary>
    internal static Bitmap? CaptureScreen()
    {
        if (NTPlatform.Current is not IPlatformScreenCapture capture)
        {
            return null;
        }

        List<Form> forms = [.. Forms().Where(f => f.Visible && f.TopLevel)];
        if (forms.Count == 0)
        {
            return null;
        }

        Rectangle area = forms.Select(VisibleBounds).Aggregate(Rectangle.Union);
        try
        {
            return capture.CaptureScreen(area);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>The screen rectangle of the visible frame of a top-level form (its bounds without the invisible margin).</summary>
    internal static Rectangle VisibleBounds(Form form)
    {
        Rectangle frame = NTFormChrome.GetVisibleFrame(form);
        frame.Offset(form.Location);
        return frame;
    }

    /// <summary>Scales a picture down to at most <paramref name="maxSize"/> pixels wide or high.</summary>
    internal static Bitmap Fit(Bitmap picture, int maxSize)
    {
        if (maxSize <= 0 || picture.Width <= maxSize && picture.Height <= maxSize)
        {
            return picture;
        }

        float ratio = Math.Min((float)maxSize / picture.Width, (float)maxSize / picture.Height);
        var scaled = new Bitmap(Math.Max(1, (int)(picture.Width * ratio)), Math.Max(1, (int)(picture.Height * ratio)), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(picture, new Rectangle(Point.Empty, scaled.Size));
        }

        picture.Dispose();
        return scaled;
    }

    internal static byte[] Png(Bitmap picture)
    {
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
