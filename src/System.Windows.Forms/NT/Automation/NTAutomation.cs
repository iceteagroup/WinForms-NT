// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

/// <summary>An action or a data request of automation that cannot be done (a row out of range, an unknown item): its message says why.</summary>
internal sealed class NTAutomationException(string message) : InvalidOperationException(message);

/// <summary>
///  What the controls' automation (their <see cref="IAutomationActions"/> and <see cref="IAutomationData"/>, in the
///  *.Automation.cs files) shares: arguments, items by index or text, tree nodes by path, real clicks on an item, pages of
///  rows. The MCP agent (docs/MCP.md) uses it too. On the UI thread.
/// </summary>
internal static partial class NTAutomation
{
    /// <summary>The length a cell's text is shortened to in a page of data.</summary>
    internal const int CellLength = 200;

    // ---------------------------------------------------------------------------------------------------------
    // Windows and forms
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The top-level windows that are shown, in the order of the window manager (the last on top).</summary>
    internal static List<NTTopLevelWindow> Windows() => [.. NTWindowManager.Windows.Where(w => !w.IsDisposed && w.Window.Visible)];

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

    internal static bool IsToolTip(Control root) => root.GetType().Name.Contains("ToolTip", StringComparison.Ordinal);

    /// <summary>A text without the mnemonic '&amp;' and a trailing '.', ':' or space (how a user names a button).</summary>
    internal static string Plain(string? text) => (text ?? "").Replace("&", "", StringComparison.Ordinal).TrimEnd('.', ' ', ':');

    internal static string? Shorten(string? text, int length = CellLength) => text is null ? null : text.Length > length ? text[..length] + "..." : text;

    // ---------------------------------------------------------------------------------------------------------
    // Arguments
    // ---------------------------------------------------------------------------------------------------------

    internal static AutomationActionParameter Parameter(string name, Type type, string description, bool required = true)
        => new(name, type, description, required);

    internal static object Required(IReadOnlyDictionary<string, object?> arguments, string name)
        => arguments.TryGetValue(name, out object? value) && value is not null ? value : throw new NTAutomationException($"the argument '{name}' is needed");

    /// <summary>A text argument that must be given (a number given for it is its text).</summary>
    internal static string RequiredText(IReadOnlyDictionary<string, object?> arguments, string name)
        => Convert.ToString(Required(arguments, name), CultureInfo.InvariantCulture) ?? "";

    internal static string? Text(IReadOnlyDictionary<string, object?> arguments, string name)
        => arguments.TryGetValue(name, out object? value) && value is not null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

    internal static int Int(IReadOnlyDictionary<string, object?> arguments, string name) => Required(arguments, name) switch
    {
        int i => i,
        string s when int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) => parsed,
        IConvertible c => c.ToInt32(CultureInfo.InvariantCulture),
        var other => throw new NTAutomationException($"the argument '{name}' must be a number, not '{other}'"),
    };

    internal static bool Bool(IReadOnlyDictionary<string, object?> arguments, string name, bool fallback)
        => arguments.TryGetValue(name, out object? value) && value is not null
            ? value is bool b ? b : Convert.ToString(value, CultureInfo.InvariantCulture) is "true" or "1" or "checked" or "yes"
            : fallback;

    /// <summary>A list argument: an array, or one value.</summary>
    internal static List<object> List(IReadOnlyDictionary<string, object?> arguments, string name) => Required(arguments, name) switch
    {
        string one => [one],
        IEnumerable many => [.. many.Cast<object?>().Where(o => o is not null).Select(o => o!)],
        var one => [one],
    };

    /// <summary>A check state by name: checked (or true), unchecked (or false), indeterminate.</summary>
    internal static CheckState State(string? state) => (state ?? "checked").ToLowerInvariant() switch
    {
        "unchecked" or "false" or "0" or "no" => CheckState.Unchecked,
        "indeterminate" => CheckState.Indeterminate,
        _ => CheckState.Checked,
    };

    // ---------------------------------------------------------------------------------------------------------
    // Items, nodes, clicks
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>An item by index (a number) or by its text as displayed.</summary>
    internal static int ItemIndex(int count, Func<int, string?> text, object item)
    {
        if (item is int or long or short or double or float or decimal)
        {
            int index = Convert.ToInt32(item, CultureInfo.InvariantCulture);
            return index >= 0 && index < count ? index : throw new NTAutomationException($"index {index} is out of range ({count} items)");
        }

        string wanted = Convert.ToString(item, CultureInfo.InvariantCulture) ?? "";
        for (int i = 0; i < count; i++)
        {
            if (text(i) == wanted)
            {
                return i;
            }
        }

        if (int.TryParse(wanted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0 && parsed < count)
        {
            return parsed;
        }

        throw new NTAutomationException($"no item '{wanted}' ({count} items)");
    }

    /// <summary>A tree node by the path of child indexes from the roots (2/0/1), or by its text (or a path of texts).</summary>
    internal static TreeNode FindNode(TreeView tree, string path, bool expand)
    {
        TreeNodeCollection nodes = tree.Nodes;
        TreeNode? node = null;
        foreach (string part in path.Split('/'))
        {
            if (node is not null && expand)
            {
                node.Expand();
            }

            node = int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int at)
                ? at < nodes.Count ? nodes[at] : throw new NTAutomationException($"the tree has no node {path} ({nodes.Count} nodes at that level)")
                : nodes.Cast<TreeNode>().FirstOrDefault(n => n.Text == part)
                    ?? (node is null ? tree.Nodes.Find(part, searchAllChildren: true).FirstOrDefault() ?? AllNodes(tree.Nodes).FirstOrDefault(n => n.Text == part) : null)
                    ?? throw new NTAutomationException($"the tree has no node '{part}'");
            nodes = node.Nodes;
        }

        return node ?? throw new NTAutomationException("no node was named");
    }

    internal static IEnumerable<TreeNode> AllNodes(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            yield return node;
            foreach (TreeNode child in AllNodes(node.Nodes))
            {
                yield return child;
            }
        }
    }

    /// <summary>A real click (or double click) in the middle of a rectangle of a control's client area.</summary>
    internal static IReadOnlyDictionary<string, object?> Click(Control control, Rectangle area, bool twice)
    {
        if (area.Width <= 0 || area.Height <= 0)
        {
            throw new NTAutomationException("the item is not on screen (scrolled away, or its container is too small)");
        }

        NTAutomationInput.WindowPoint point = NTAutomationInput.At(control, area.X + area.Width / 2, area.Y + Math.Min(area.Height / 2, 12));
        if (twice)
        {
            NTAutomationInput.DoubleClick(point);
        }
        else
        {
            NTAutomationInput.Click(point);
        }

        return new Dictionary<string, object?> { ["clicked"] = area };
    }

    /// <summary>Focuses a control and types text into it, as keys.</summary>
    internal static IReadOnlyDictionary<string, object?> Type(Control control, string text)
    {
        if (!control.Focus())
        {
            throw new NTAutomationException($"{control.GetType().Name} '{control.Name}' cannot take the focus");
        }

        NTAutomationInput.Type(NTAutomationInput.ActiveWindow(), text);
        return new Dictionary<string, object?> { ["text"] = control.Text };
    }

    // ---------------------------------------------------------------------------------------------------------
    // Pages of data
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>Whether a column (by name, header text or index) is among those asked for.</summary>
    internal static bool Wanted(IReadOnlyList<string>? wanted, string? name, string? header, int index)
        => wanted is null || wanted.Any(w => w.Equals(name, StringComparison.OrdinalIgnoreCase) || Plain(w).Equals(Plain(header), StringComparison.OrdinalIgnoreCase)
            || w == index.ToString(CultureInfo.InvariantCulture));

    /// <summary>A cell as a page of data carries it: numbers and booleans as they are, other values as shortened text.</summary>
    internal static object? Cell(object? value) => value switch
    {
        null or DBNull => null,
        string text => Shorten(text),
        bool or byte or short or int or long or float or double or decimal => value,
        _ => Shorten(Convert.ToString(value, CultureInfo.CurrentCulture)),
    };

    /// <summary>
    ///  A page of a list of objects (a data source, a published list): one column per browsable property, or one ("value")
    ///  for simple values; the displayed texts (the properties' converters), and the values themselves on request.
    /// </summary>
    internal static AutomationDataPage ListPage(IList items, PropertyDescriptorCollection? properties, int offset, int limit, AutomationDataOptions options, string kind)
    {
        Type? itemType = items.Cast<object?>().FirstOrDefault(i => i is not null)?.GetType();
        bool simple = properties is null && (itemType is null || itemType.IsPrimitive || itemType == typeof(string) || itemType == typeof(decimal) || itemType == typeof(DateTime) || itemType.IsEnum);
        properties ??= simple ? null : TypeDescriptor.GetProperties(itemType!);
        List<PropertyDescriptor> shown = simple || properties is null
            ? []
            : [.. properties.Cast<PropertyDescriptor>().Where(p => p.IsBrowsable).Select((p, i) => (p, i))
                .Where(x => Wanted(options.Columns, x.p.Name, x.p.DisplayName, x.i)).Select(x => x.p)];
        string[] columns = simple ? ["value"] : [.. shown.Select(p => p.Name)];
        var rows = new List<IReadOnlyList<object?>>();
        var values = options.UnderlyingValues ? new List<IReadOnlyList<object?>>() : null;
        int end = Math.Min(items.Count, offset + limit);
        for (int i = offset; i < end; i++)
        {
            object? item = items[i];
            if (simple)
            {
                rows.Add([Cell(item)]);
                values?.Add([Cell(item)]);
                continue;
            }

            var row = new object?[shown.Count];
            var raw = values is null ? null : new object?[shown.Count];
            for (int c = 0; c < shown.Count; c++)
            {
                object? value;
                try
                {
                    value = item is null ? null : shown[c].GetValue(item);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    value = "(" + ex.GetType().Name + ")";
                }

                row[c] = value is null or bool or string || value.GetType().IsPrimitive || value is decimal
                    ? Cell(value)
                    : Cell(shown[c].Converter?.ConvertToString(null, CultureInfo.CurrentCulture, value) ?? value);
                if (raw is not null)
                {
                    raw[c] = Cell(value);
                }
            }

            rows.Add(row);
            values?.Add(raw!);
        }

        return new AutomationDataPage(columns, rows, items.Count)
        {
            Values = values,
            Details = new Dictionary<string, object?>
            {
                ["kind"] = kind,
                ["columns"] = simple
                    ? new[] { new Dictionary<string, object?> { ["name"] = "value", ["type"] = itemType?.Name } }
                    : shown.Select(p => new Dictionary<string, object?> { ["name"] = p.Name, ["type"] = p.PropertyType.Name }).ToArray(),
            },
        };
    }

    /// <summary>The list behind a data source, through a control's BindingContext, or <see langword="null"/>.</summary>
    internal static CurrencyManager? Manager(Control control, object? dataSource, string? dataMember)
        => dataSource is null ? null : (control.BindingContext ?? new BindingContext())[dataSource, dataMember ?? ""] as CurrencyManager;
}

/// <summary>
///  The actions of a kind of control, for its explicit <see cref="IAutomationActions"/> implementation: what each is
///  called, does and takes, and how it runs. A derived control's table adds to its base's (<see cref="With"/>).
/// </summary>
internal sealed class NTAutomationActions
{
    internal sealed record Entry(AutomationActionInfo Info, Func<object, IReadOnlyDictionary<string, object?>, object?> Run);

    private readonly Entry[] _entries;

    internal NTAutomationActions(params Entry[] entries) => _entries = entries;

    /// <summary>An action of a control of type <typeparamref name="T"/>.</summary>
    internal static Entry Action<T>(string name, string description, AutomationActionParameter[] parameters, Func<T, IReadOnlyDictionary<string, object?>, object?> run)
        => new(new AutomationActionInfo(name, description, parameters), (target, arguments) => run((T)target, arguments));

    /// <summary>This table and more actions (those with the same name replace these).</summary>
    internal NTAutomationActions With(params Entry[] more)
        => new([.. _entries.Where(e => !more.Any(m => m.Info.Name == e.Info.Name)), .. more]);

    internal IEnumerable<AutomationActionInfo> Infos => _entries.Select(e => e.Info);

    internal object? Invoke(object target, string action, IReadOnlyDictionary<string, object?> arguments)
    {
        string name = action.Replace('-', '_');
        Entry entry = _entries.FirstOrDefault(e => e.Info.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? throw new NTAutomationException($"{target.GetType().Name} has no action '{action}' ({string.Join(", ", _entries.Select(e => e.Info.Name))})");
        return entry.Run(target, arguments);
    }
}
