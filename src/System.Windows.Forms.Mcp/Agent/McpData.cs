// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Forms.Automation;
using WinFormsNT.Mcp;

namespace System.Windows.Forms.Mcp;

/// <summary>
///  The tool "data" (docs/MCP.md, "Reading data"): the content of a control as the user sees it, a page at a time
///  (offset, limit). From, in this order: what the application published ([AutomationData] list properties, an
///  <see cref="IAutomationData"/> of its own), the control's own <see cref="IAutomationData"/> (the data controls of
///  WinForms-NT: DataGridView, ListView, ListBox, CheckedListBox, ComboBox, DomainUpDown, TreeView, TabControl,
///  DataRepeater; the *.Automation.cs files), and the list behind any control with a DataSource. On the UI thread.
/// </summary>
internal static class McpData
{
    internal static JsonObject Read(object target, JsonObject args)
    {
        int offset = Math.Max(0, McpTools.Int(args, "offset") ?? 0);
        int limit = Math.Clamp(McpTools.Int(args, "limit") ?? 100, 1, 1000);
        string? source = McpTools.Str(args, "source");
        var options = new AutomationDataOptions(
            args["columns"] is JsonArray list ? [.. list.Select(c => c?.ToString() ?? "")] : null,
            McpTools.Bool(args, "values") ?? false);

        PropertyInfo[] properties = PublishedProperties(target.GetType());
        var sources = new JsonArray();
        if (target is IAutomationData)
        {
            sources.Add(new JsonObject { ["name"] = "data", ["from"] = McpActions.FromApplication(target, typeof(IAutomationData)) ? "application" : "control" });
        }

        foreach (PropertyInfo property in properties)
        {
            AutomationDataAttribute attribute = property.GetCustomAttribute<AutomationDataAttribute>()!;
            sources.Add(new JsonObject { ["name"] = attribute.Name ?? property.Name, ["description"] = attribute.Description, ["from"] = "application" });
        }

        AutomationDataPage page;
        string? from;
        try
        {
            (page, from) = Choose(target, source, properties, offset, limit, options);
        }
        catch (NTAutomationException ex)
        {
            throw new McpToolException(ex.Message);
        }

        JsonObject result = Format(target, page, offset, limit);
        if (from is not null)
        {
            result["source"] = from;
        }

        if (sources.Count > 1)
        {
            result["sources"] = sources;
        }

        return result;
    }

    /// <summary>The page to answer with, and the published source it comes from (null: the control's own, or its data source).</summary>
    private static (AutomationDataPage Page, string? Source) Choose(object target, string? source, PropertyInfo[] properties, int offset, int limit, AutomationDataOptions options)
    {
        IAutomationData? data = target as IAutomationData;
        if (source is not null)
        {
            if (source.Equals("data", StringComparison.OrdinalIgnoreCase) && data is not null)
            {
                return (data.GetData(offset, limit, options), null);
            }

            PropertyInfo property = properties.FirstOrDefault(p => (p.GetCustomAttribute<AutomationDataAttribute>()!.Name ?? p.Name).Equals(source, StringComparison.OrdinalIgnoreCase))
                ?? throw new McpToolException($"no data '{source}' (sources: {string.Join(", ", properties.Select(p => p.GetCustomAttribute<AutomationDataAttribute>()!.Name ?? p.Name).Prepend(data is null ? null : "data").Where(n => n is not null))})");
            return (PropertyPage(target, property, offset, limit, options), property.GetCustomAttribute<AutomationDataAttribute>()!.Name ?? property.Name);
        }

        // What the application published first: its own IAutomationData, then its [AutomationData] properties.
        if (data is not null && McpActions.FromApplication(target, typeof(IAutomationData)))
        {
            return (data.GetData(offset, limit, options), "data");
        }

        if (properties.Length > 0)
        {
            return (PropertyPage(target, properties[0], offset, limit, options), properties[0].GetCustomAttribute<AutomationDataAttribute>()!.Name ?? properties[0].Name);
        }

        if (data is not null)
        {
            return (data.GetData(offset, limit, options), null);
        }

        if (target is Control control && DataSourceOf(control) is { } bound && NTAutomation.Manager(control, bound.DataSource, bound.DataMember) is { } manager)
        {
            AutomationDataPage page = NTAutomation.ListPage(manager.List, manager.GetItemProperties(), offset, limit, options, "bound");
            var details = new Dictionary<string, object?>(page.Details!) { ["position"] = manager.Position };
            return (page with { Details = details }, null);
        }

        throw new McpToolException($"'data' reads controls that give their data (IAutomationData: the data, list, date, value and Modern controls of WinForms-NT, "
            + $"docs/MCP.md, \"Reading data\"), [AutomationData] properties, or a DataSource; {target.GetType().Name} has none");
    }

    private static AutomationDataPage PropertyPage(object target, PropertyInfo property, int offset, int limit, AutomationDataOptions options)
    {
        object? value = property.GetValue(target);
        if (value is not IEnumerable enumerable || value is string)
        {
            throw new McpToolException($"{target.GetType().Name}.{property.Name} is not a list");
        }

        return NTAutomation.ListPage(value as IList ?? enumerable.Cast<object?>().ToList(), null, offset, limit, options, "published");
    }

    /// <summary>A page as the tool answers it: the details, the columns (described when the control says more than their names), rows, paging.</summary>
    private static JsonObject Format(object target, AutomationDataPage page, int offset, int limit)
    {
        var result = new JsonObject { ["target"] = McpEngine.Describe(target), ["kind"] = "data" };
        JsonNode? described = null;
        if (page.Details is not null)
        {
            foreach ((string key, object? value) in page.Details)
            {
                if (key == "columns")
                {
                    described = McpEngine.ToJson(value, 1);
                }
                else
                {
                    result[key] = McpEngine.ToJson(value, 1);
                }
            }
        }

        result["columns"] = described ?? new JsonArray([.. page.Columns.Select(c => (JsonNode)new JsonObject { ["name"] = c })]);
        result["rows"] = Rows(page.Rows, limit);
        if (page.Values is not null)
        {
            result["values"] = Rows(page.Values, limit);
        }

        int returned = Math.Min(page.Rows.Count, limit);
        result["count"] = page.Count;
        result["offset"] = offset;
        result["returned"] = returned;
        if (offset + returned < page.Count)
        {
            result["more"] = true;
        }

        return result;
    }

    private static JsonArray Rows(IReadOnlyList<IReadOnlyList<object?>> rows, int limit)
        => new([.. rows.Take(limit).Select(r => (JsonNode)new JsonArray([.. r.Select(c => McpEngine.ToJson(NTAutomation.Cell(c), 1))]))]);

    // ---------------------------------------------------------------------------------------------------------
    // Published by the application
    // ---------------------------------------------------------------------------------------------------------

    private static readonly Dictionary<Type, PropertyInfo[]> s_published = [];

    private static PropertyInfo[] PublishedProperties(Type type)
    {
        lock (s_published)
        {
            if (!s_published.TryGetValue(type, out PropertyInfo[]? properties))
            {
                properties = [.. type.GetProperties(BindingFlags.Instance | BindingFlags.Public)
                    .Where(p => p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<AutomationDataAttribute>() is not null)];
                s_published[type] = properties;
            }

            return properties;
        }
    }

    /// <summary>Whether the application published data for a control ([AutomationData], or an IAutomationData of its own): tree marks it.</summary>
    internal static bool Publishes(object target)
        => PublishedProperties(target.GetType()).Length > 0 || target is IAutomationData && McpActions.FromApplication(target, typeof(IAutomationData));

    private static (object DataSource, string DataMember)? DataSourceOf(Control control)
    {
        object? source = control.GetType().GetProperty("DataSource")?.GetValue(control);
        if (source is null)
        {
            return null;
        }

        string member = control.GetType().GetProperty("DataMember")?.GetValue(control) as string ?? "";
        return (source, member);
    }
}
