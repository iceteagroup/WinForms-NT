// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Automation;
using System.Windows.Forms.PropertyGridInternal;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a property grid and read from it (docs/MCP.md, "Actions", "Reading data").
// Properties are named by name or label (a nested one by a dotted path, Font.Size), in a category when one is given.
public partial class PropertyGrid : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_automationProperty = NTAutomation.Parameter("property", typeof(string),
        "The property: its name or its label (a nested one: Font.Size).");

    private static readonly AutomationActionParameter s_automationCategory = NTAutomation.Parameter("category", typeof(string),
        "Its category, when the name is in several.", required: false);

    private static readonly NTAutomationActions s_propertyGridActions = new(
        NTAutomationActions.Action<PropertyGrid>("select_property", "Selects a property's row (its category and parents expanded); the help pane shows its description.",
            [s_automationProperty, s_automationCategory], (g, a) =>
        {
            GridEntry entry = g.NTAutomationSelect(g.NTAutomationProperty(NTAutomation.RequiredText(a, "property"), NTAutomation.Text(a, "category")));
            return new Dictionary<string, object?> { ["selected"] = entry.Label, ["value"] = NTAutomationValueText(entry) };
        }),
        NTAutomationActions.Action<PropertyGrid>("edit_property", "Sets a property as the user's edit of its value would: the text is converted by the property's converter, the grid commits it (PropertyValueChanged runs; a value the property refuses fails with its reason, without the grid's error dialog).",
            [s_automationProperty, NTAutomation.Parameter("value", typeof(object), "The new value, as the grid shows it (text), or a number or boolean."), s_automationCategory],
            (g, a) => g.NTAutomationEdit(NTAutomation.RequiredText(a, "property"), NTAutomation.Text(a, "category"), NTAutomation.Required(a, "value"))),
        NTAutomationActions.Action<PropertyGrid>("expand", "Expands a category or an expandable property (Font, Size...).",
            [NTAutomation.Parameter("item", typeof(string), "The category or the property."), s_automationCategory],
            (g, a) => g.NTAutomationExpand(NTAutomation.RequiredText(a, "item"), NTAutomation.Text(a, "category"), expand: true)),
        NTAutomationActions.Action<PropertyGrid>("collapse", "Collapses a category or an expandable property.",
            [NTAutomation.Parameter("item", typeof(string), "The category or the property."), s_automationCategory],
            (g, a) => g.NTAutomationExpand(NTAutomation.RequiredText(a, "item"), NTAutomation.Text(a, "category"), expand: false)));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_propertyGridActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments) => s_propertyGridActions.Invoke(this, action, arguments);

    /// <summary>
    ///  The properties, one row each in the grid's order (those in collapsed categories too; the nested ones of expanded
    ///  properties after them, named by a dotted path): category, name, label, the value as displayed, type, whether it is
    ///  read-only, selected, expanded.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit)
    {
        var rows = new List<object?[]>();
        var categories = new List<Dictionary<string, object?>>();
        GridEntry? selected = _gridView.SelectedGridEntry;
        if (_rootEntry is not null)
        {
            foreach (GridEntry child in _rootEntry.Children)
            {
                if (child is CategoryGridEntry category)
                {
                    categories.Add(new Dictionary<string, object?> { ["name"] = category.PropertyLabel, ["expanded"] = category.InternalExpanded });
                    foreach (GridEntry property in category.Children)
                    {
                        Walk(property, category.PropertyLabel, "");
                    }
                }
                else
                {
                    Walk(child, child.PropertyCategory, "");
                }
            }
        }

        return NTAutomation.RowsPage(["Category", "Name", "Label", "Value", "Type", "ReadOnly", "Selected", "Expanded"], rows, offset, limit, new Dictionary<string, object?>
        {
            ["kind"] = "PropertyGrid",
            ["selected_object"] = SelectedObjects.Length == 1 ? SelectedObject?.GetType().Name : $"{SelectedObjects.Length} objects",
            ["selected"] = selected?.Label,
            ["sort"] = PropertySort.ToString(),
            ["categories"] = categories.ToArray(),
        });

        void Walk(GridEntry entry, string? category, string prefix)
        {
            string name = prefix + (entry.PropertyName ?? entry.Label);
            rows.Add([category, name, entry.Label, NTAutomationValueText(entry), entry.PropertyType?.Name, entry.ShouldRenderReadOnly, entry == selected, entry.Expandable ? entry.InternalExpanded : null]);

            // Only the children the user has opened: those of a collapsed property may not exist yet (creating them reads values).
            if (entry.Expandable && entry.InternalExpanded)
            {
                foreach (GridEntry child in entry.Children)
                {
                    Walk(child, category, name + ".");
                }
            }
        }
    }

    private static string? NTAutomationValueText(GridEntry entry)
    {
        try
        {
            return entry.GetPropertyTextValue();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return "(" + ex.GetType().Name + ")";
        }
    }

    /// <summary>The top-level properties (in their categories), with their category.</summary>
    private IEnumerable<(GridEntry Entry, string Category)> NTAutomationProperties()
    {
        if (_rootEntry is null)
        {
            yield break;
        }

        foreach (GridEntry child in _rootEntry.Children)
        {
            if (child is CategoryGridEntry category)
            {
                foreach (GridEntry property in category.Children)
                {
                    yield return (property, category.PropertyLabel);
                }
            }
            else
            {
                yield return (child, child.PropertyCategory);
            }
        }
    }

    private static bool NTAutomationNames(GridEntry entry, string wanted)
        => string.Equals(entry.PropertyName, wanted, StringComparison.OrdinalIgnoreCase) || NTAutomation.Names(wanted, entry.Label, null);

    /// <summary>A property by name or label (nested ones by a dotted path), in a category when one is given.</summary>
    private GridEntry NTAutomationProperty(string property, string? category)
    {
        if (_rootEntry is null)
        {
            throw new NTAutomationException("the property grid shows no object (SelectedObject is null)");
        }

        List<(GridEntry Entry, string Category)> all = [.. NTAutomationProperties()
            .Where(p => category is null || NTAutomation.Names(category, p.Category, null))];
        if (category is not null && all.Count == 0)
        {
            throw new NTAutomationException($"no category '{category}' (categories: {string.Join(", ", NTAutomationProperties().Select(p => p.Category).Distinct())})");
        }

        // The whole text first: a label may contain a dot.
        if (all.FirstOrDefault(p => NTAutomationNames(p.Entry, property)).Entry is { } whole)
        {
            return whole;
        }

        string[] parts = property.Split('.');
        GridEntry entry = all.FirstOrDefault(p => NTAutomationNames(p.Entry, parts[0])).Entry
            ?? throw new NTAutomationException($"no property '{parts[0]}'{(category is null ? "" : $" in '{category}'")} (properties: {string.Join(", ", all.Select(p => p.Entry.PropertyName ?? p.Entry.Label).Take(40))})");
        for (int i = 1; i < parts.Length; i++)
        {
            if (!entry.Expandable)
            {
                throw new NTAutomationException($"the property '{string.Join('.', parts[..i])}' has no properties of its own");
            }

            // GridItems creates the children of an entry that was never expanded.
            string part = parts[i];
            List<GridEntry> children = [.. entry.GridItems.OfType<GridEntry>()];
            entry = children.FirstOrDefault(c => NTAutomationNames(c, part))
                ?? throw new NTAutomationException($"'{string.Join('.', parts[..i])}' has no property '{part}' (properties: {string.Join(", ", children.Select(c => c.PropertyName ?? c.Label))})");
        }

        return entry;
    }

    /// <summary>Selects an entry's row, its category and parents expanded first (the view selects only the rows it shows).</summary>
    private GridEntry NTAutomationSelect(GridEntry entry)
    {
        var parents = new List<GridEntry>();
        for (GridEntry? parent = entry.ParentGridEntry; parent is not null && parent != _rootEntry; parent = parent.ParentGridEntry)
        {
            parents.Insert(0, parent);
        }

        foreach (GridEntry parent in parents)
        {
            if (!parent.InternalExpanded)
            {
                parent.Expanded = true;
            }
        }

        SelectedGridItem = entry;
        if (_gridView.SelectedGridEntry != entry)
        {
            _gridView.SelectGridEntry(entry, pageIn: true);
        }

        return _gridView.SelectedGridEntry ?? entry;
    }

    /// <summary>
    ///  Sets a property through the grid's own commit (PropertyGridView.CommitValue: the designer's transaction and
    ///  change notifications, the edit box updated, PropertyValueChanged), as the user's edit ends. The text is converted
    ///  first, so that a value the converter refuses fails here with the reason instead of in the grid's error dialog.
    ///  Before the grid has built its rows, through the property descriptor.
    /// </summary>
    private Dictionary<string, object?> NTAutomationEdit(string property, string? category, object given)
    {
        if (_rootEntry is null && SelectedObject is { } target
            && TypeDescriptor.GetProperties(target).Cast<PropertyDescriptor>().FirstOrDefault(p => p.Name.Equals(property, StringComparison.OrdinalIgnoreCase) || NTAutomation.Names(property, p.DisplayName, null)) is { } descriptor)
        {
            if (descriptor.IsReadOnly)
            {
                throw new NTAutomationException($"the property '{descriptor.Name}' is read-only");
            }

            object? converted = NTAutomationConvert(descriptor.Converter, descriptor.PropertyType, given, descriptor.Name, null);
            try
            {
                descriptor.SetValue(target, converted);
            }
            catch (Exception ex) when (!ex.IsCriticalException())
            {
                Exception reason = ex is Reflection.TargetInvocationException { InnerException: { } inner } ? inner : ex;
                throw new NTAutomationException($"the property '{descriptor.Name}' refused the value '{given}': {reason.Message}");
            }

            Refresh();
            return new Dictionary<string, object?> { ["property"] = descriptor.Name, ["value"] = descriptor.Converter.ConvertToString(descriptor.GetValue(target)) };
        }

        GridEntry entry = NTAutomationProperty(property, category);
        if (entry.ShouldRenderReadOnly || !entry.IsValueEditable)
        {
            throw new NTAutomationException($"the property '{entry.Label}' is read-only");
        }

        object? value = NTAutomationConvert(entry.TypeConverter, entry.PropertyType, given, entry.Label, entry);
        entry = NTAutomationSelect(entry);
        if (_gridView.NTAutomationCommit(entry, value) is { } refused)
        {
            throw new NTAutomationException($"the property '{entry.Label}' refused the value '{given}': {refused.Message}");
        }

        GridEntry current = _gridView.SelectedGridEntry ?? entry;
        return new Dictionary<string, object?> { ["property"] = current.Label, ["value"] = NTAutomationValueText(current) };
    }

    /// <summary>
    ///  The value of an argument for a property: a text through the converter (in the culture the grid displays with), a
    ///  number or boolean as it is when the property's type takes it.
    /// </summary>
    private static object? NTAutomationConvert(TypeConverter converter, Type? type, object given, string? name, ITypeDescriptorContext? context)
    {
        Type? plain = type is null ? null : Nullable.GetUnderlyingType(type) ?? type;
        if (given is not string && plain is not null)
        {
            if (plain.IsInstanceOfType(given))
            {
                return given;
            }

            if ((plain.IsPrimitive || plain == typeof(decimal)) && given is IConvertible)
            {
                try
                {
                    return Convert.ChangeType(given, plain, CultureInfo.InvariantCulture);
                }
                catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
                {
                    throw new NTAutomationException($"'{given}' is not a valid value for {name}: {ex.Message}");
                }
            }
        }

        string text = given as string ?? Convert.ToString(given, CultureInfo.InvariantCulture) ?? "";
        if (!converter.CanConvertFrom(context, typeof(string)))
        {
            if (plain is null || plain == typeof(string) || plain == typeof(object))
            {
                return text;
            }

            throw new NTAutomationException($"the property {name} ({plain.Name}) cannot be set from text: it is edited with its editor");
        }

        try
        {
            return converter.ConvertFromString(context, CultureInfo.CurrentCulture, text);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new NTAutomationException($"'{text}' is not a valid value for {name}: {(ex.InnerException ?? ex).Message}");
        }
    }

    private Dictionary<string, object?> NTAutomationExpand(string item, string? category, bool expand)
    {
        GridEntry? entry = category is null && _rootEntry is not null
            ? _rootEntry.Children.OfType<CategoryGridEntry>().FirstOrDefault(c => NTAutomation.Names(item, c.PropertyLabel, null))
            : null;
        entry ??= NTAutomationProperty(item, category);
        if (!entry.Expandable)
        {
            throw new NTAutomationException($"the property '{entry.Label}' cannot be expanded");
        }

        if (expand && entry is not CategoryGridEntry)
        {
            NTAutomationSelect(entry);
        }

        entry.Expanded = expand;
        return new Dictionary<string, object?> { ["item"] = entry.Label, ["expanded"] = entry.InternalExpanded };
    }
}
