// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Windows.Forms.Automation;

namespace System.Windows.Forms;

// WinForms-NT: what automation can do with a query builder and read from it (docs/MCP.md, "Actions", "Reading data").
// The edits go through the control's model (Root, its groups and rules), validated as the editors' are, so that
// RuleAdded, RuleRemoved and QueryChanged are raised. Conditions are named by their row in the data (depth first:
// a group's rules, then its child groups), groups by their path of child indexes ("root", "0", "0/1").
public partial class QueryBuilder : IAutomationActions, IAutomationData
{
    private static readonly AutomationActionParameter s_queryCondition = NTAutomation.Parameter("condition", typeof(int), "The condition: its row in the data (from 0).");
    private static readonly AutomationActionParameter s_queryGroup = NTAutomation.Parameter("group", typeof(string), "The group: its path (root, 0, 0/1; default: root).", required: false);
    private static readonly AutomationActionParameter s_queryField = NTAutomation.Parameter("field", typeof(string), "The field: its name or text.", required: false);
    private static readonly AutomationActionParameter s_queryOperator = NTAutomation.Parameter("operator", typeof(string),
        "The comparison: Equal, NotEqual, GreaterThan, GreaterThanOrEqual, LessThan, LessThanOrEqual, Contains, StartsWith, IsNull, IsNotNull (or =, !=, >, >=, <, <=, or its text).", required: false);
    private static readonly AutomationActionParameter s_queryValue = NTAutomation.Parameter("value", typeof(object), "The value (a number, true/false, a date yyyy-MM-dd, a choice, text).", required: false);

    private static readonly NTAutomationActions s_queryBuilderActions = new(
        NTAutomationActions.Action<QueryBuilder>("add_condition", "Adds a condition to a group (default: the first field, equal, its default value).",
            [s_queryGroup, s_queryField, s_queryOperator, s_queryValue], (q, a) => q.NTAutomationAdd(a)),
        NTAutomationActions.Action<QueryBuilder>("remove_condition", "Removes a condition.", [s_queryCondition], (q, a) =>
        {
            (QueryGroup group, string path, int index) = q.NTAutomationCondition(a);
            q.NTAutomationEdit(() => group.Rules.RemoveAt(index));
            return q.NTAutomationResult(path);
        }),
        NTAutomationActions.Action<QueryBuilder>("set_condition", "Changes a condition's field, comparison and value (those not given stay).",
            [s_queryCondition, s_queryField, s_queryOperator, s_queryValue], (q, a) => q.NTAutomationSet(a)),
        NTAutomationActions.Action<QueryBuilder>("add_group", "Adds a nested group to a group.",
            [s_queryGroup, NTAutomation.Parameter("logic", typeof(string), "How its conditions join: and (default) or or.", required: false)], (q, a) =>
        {
            QueryGroup parent = q.NTAutomationGroup(NTAutomation.Text(a, "group"), out string path);
            QueryGroup child = new() { Logic = NTAutomation.Text(a, "logic") is { } logic ? NTAutomation.ValuesEnum<QueryLogic>(logic, "logic") : QueryLogic.And };
            q.NTAutomationEdit(() => parent.Groups.Add(child));
            return q.NTAutomationResult(NTAutomationPath(path, parent.Groups.Count - 1));
        }),
        NTAutomationActions.Action<QueryBuilder>("remove_group", "Removes a nested group and its conditions.",
            [NTAutomation.Parameter("group", typeof(string), "The group's path (0, 0/1).")], (q, a) =>
        {
            string spec = NTAutomation.RequiredText(a, "group");
            QueryGroup group = q.NTAutomationGroup(spec, out string path);
            if (ReferenceEquals(group, q.root))
            {
                throw new NTAutomationException("the root group cannot be removed (clear empties it)");
            }

            int slash = path.LastIndexOf('/');
            QueryGroup parent = q.NTAutomationGroup(slash < 0 ? null : path[..slash], out _);
            q.NTAutomationEdit(() => parent.Groups.Remove(group));
            return q.NTAutomationResult(path);
        }),
        NTAutomationActions.Action<QueryBuilder>("set_logic", "Sets how a group's conditions join: and or or.",
            [s_queryGroup, NTAutomation.Parameter("logic", typeof(string), "and or or.")], (q, a) =>
        {
            QueryGroup group = q.NTAutomationGroup(NTAutomation.Text(a, "group"), out string path);
            QueryLogic logic = NTAutomation.ValuesEnum<QueryLogic>(NTAutomation.RequiredText(a, "logic"), "logic");
            q.NTAutomationEdit(() => group.Logic = logic);
            return q.NTAutomationResult(path);
        }),
        NTAutomationActions.Action<QueryBuilder>("clear", "Removes every condition and group.", [], (q, a) =>
        {
            QueryLogic logic = q.root.Logic;
            q.NTAutomationEdit(() => q.Root = new QueryGroup { Logic = logic });
            return q.NTAutomationResult("root");
        }));

    IEnumerable<AutomationActionInfo> IAutomationActions.GetActions() => s_queryBuilderActions.Infos;

    object? IAutomationActions.Invoke(string action, IReadOnlyDictionary<string, object?> arguments)
    {
        if (!Enabled)
        {
            throw new NTAutomationException($"the query builder '{Name}' is disabled");
        }

        return s_queryBuilderActions.Invoke(this, action, arguments);
    }

    AutomationDataPage IAutomationData.GetData(int offset, int limit) => ((IAutomationData)this).GetData(offset, limit, new AutomationDataOptions());

    /// <summary>
    ///  The conditions, depth first: the group (its path), how its conditions join, the field, comparison and value as
    ///  shown (with the values: the field's name, the comparison's name, the literal); the groups, the fields and the
    ///  expression in the details.
    /// </summary>
    AutomationDataPage IAutomationData.GetData(int offset, int limit, AutomationDataOptions options)
    {
        var shown = new List<object?[]>();
        var values = new List<object?[]>();
        var groups = new List<Dictionary<string, object?>>();
        foreach ((QueryGroup group, string path, int depth) in NTAutomationGroups())
        {
            groups.Add(new Dictionary<string, object?>
            {
                ["path"] = path,
                ["depth"] = depth,
                ["logic"] = group.Logic.ToString(),
                ["conditions"] = group.Rules.Count,
                ["groups"] = group.Groups.Count,
            });
            for (int i = 0; i < group.Rules.Count; i++)
            {
                QueryRule rule = group.Rules[i];
                FilterField? field = Fields.FirstOrDefault(f => f.Name == rule.Field);
                string op = field is null ? rule.Operator.ToString() : Operators(field.Type).FirstOrDefault(o => o.Key == rule.Operator.ToString()).Text ?? rule.Operator.ToString();
                bool noValue = rule.Operator is QueryOperator.IsNull or QueryOperator.IsNotNull;
                string? value = noValue ? null
                    : field?.Type == FilterFieldType.Boolean ? rule.Value == "true" ? ControlText.Get("QueryBuilderDefaultTrueText", TrueText) : ControlText.Get("QueryBuilderDefaultFalseText", FalseText)
                    : rule.Value;
                shown.Add([path, i, group.Logic.ToString(), field?.Text ?? rule.Field, op, value]);
                values.Add([path, i, group.Logic.ToString(), rule.Field, rule.Operator.ToString(), noValue ? null : rule.Value]);
            }
        }

        var details = new Dictionary<string, object?>
        {
            ["expression"] = ToExpression(),
            ["groups"] = groups.ToArray(),
            ["fields"] = Fields.Select(f => new Dictionary<string, object?>
            {
                ["name"] = f.Name,
                ["text"] = f.Text,
                ["type"] = f.Type.ToString(),
                ["choices"] = f.Choices.Count > 0 ? f.Choices.ToArray() : null,
            }).ToArray(),
            ["max_depth"] = MaxDepth,
        };
        return NTAutomation.ValuesPage("query", ["Group", "Index", "Join", "Field", "Operator", "Value"], shown, values, offset, limit, options, details);
    }

    /// <summary>The groups depth first (a group's rules come before its child groups), with their paths.</summary>
    private IEnumerable<(QueryGroup Group, string Path, int Depth)> NTAutomationGroups()
    {
        var stack = new Stack<(QueryGroup, string, int)>();
        stack.Push((root, "root", 0));
        while (stack.Count > 0)
        {
            (QueryGroup group, string path, int depth) = stack.Pop();
            yield return (group, path, depth);
            for (int i = group.Groups.Count - 1; i >= 0; i--)
            {
                stack.Push((group.Groups[i], NTAutomationPath(path, i), depth + 1));
            }
        }
    }

    private static string NTAutomationPath(string parent, int index)
        => parent == "root" ? index.ToString(CultureInfo.InvariantCulture) : parent + "/" + index.ToString(CultureInfo.InvariantCulture);

    private QueryGroup NTAutomationGroup(string? spec, out string path)
    {
        spec = spec?.Trim().Trim('/');
        if (string.IsNullOrEmpty(spec) || spec.Equals("root", StringComparison.OrdinalIgnoreCase))
        {
            path = "root";
            return root;
        }

        QueryGroup group = root;
        path = "root";
        foreach (string part in spec.Split('/'))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index >= group.Groups.Count)
            {
                throw new NTAutomationException($"the query has no group '{spec}' (groups: {string.Join(", ", NTAutomationGroups().Select(g => g.Path))})");
            }

            group = group.Groups[index];
            path = NTAutomationPath(path, index);
        }

        return group;
    }

    /// <summary>A condition by its row in the data.</summary>
    private (QueryGroup Group, string Path, int Index) NTAutomationCondition(IReadOnlyDictionary<string, object?> arguments)
    {
        int wanted = NTAutomation.Int(arguments, "condition");
        int row = 0;
        foreach ((QueryGroup group, string path, _) in NTAutomationGroups())
        {
            if (wanted < row + group.Rules.Count && wanted >= row)
            {
                return (group, path, wanted - row);
            }

            row += group.Rules.Count;
        }

        throw new NTAutomationException($"condition {wanted} is out of range ({row} conditions)");
    }

    private FilterField NTAutomationField(string spec)
        => Fields.FirstOrDefault(f => f.Name == spec)
            ?? Fields.FirstOrDefault(f => f.Name.Equals(spec, StringComparison.OrdinalIgnoreCase) || NTAutomation.Plain(f.Text).Equals(NTAutomation.Plain(spec), StringComparison.OrdinalIgnoreCase))
            ?? throw new NTAutomationException($"the query builder has no field '{spec}' (fields: {string.Join(", ", Fields.Select(f => f.Name))})");

    private QueryOperator NTAutomationOperator(FilterField field, string spec)
    {
        string text = spec.Trim();
        string? key = text switch
        {
            "=" or "==" => "Equal",
            "!=" or "<>" => "NotEqual",
            ">" => "GreaterThan",
            ">=" or "≥" => "GreaterThanOrEqual",
            "<" => "LessThan",
            "<=" or "≤" => "LessThanOrEqual",
            _ => null,
        };
        List<(string Key, string Text)> allowed = Operators(field.Type);
        key ??= allowed.FirstOrDefault(o => o.Key.Equals(text.Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
            || o.Text.Equals(text, StringComparison.CurrentCultureIgnoreCase)).Key;
        return key is not null && allowed.Any(o => o.Key == key) && Enum.TryParse(key, out QueryOperator op)
            ? op
            : throw new NTAutomationException($"the field '{field.Name}' ({field.Type}) has no comparison '{spec}' ({string.Join(", ", allowed.Select(o => o.Key))})");
    }

    /// <summary>A value as the model keeps it: invariant text (numbers, true/false, yyyy-MM-dd).</summary>
    private static string NTAutomationLiteral(object value) => value switch
    {
        bool b => b ? "true" : "false",
        DateTime d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
    };

    /// <summary>A literal for a field: a boolean's or choice's text as shown is accepted too.</summary>
    private string NTAutomationValue(FilterField field, QueryOperator op, object? given, string fallback)
    {
        if (op is QueryOperator.IsNull or QueryOperator.IsNotNull)
        {
            return given is null ? "" : NTAutomationLiteral(given);
        }

        string literal = given is null ? fallback : NTAutomationLiteral(given);
        if (field.Type == FilterFieldType.Boolean)
        {
            literal = literal.Equals(ControlText.Get("QueryBuilderDefaultTrueText", TrueText), StringComparison.CurrentCultureIgnoreCase) || literal.Equals("true", StringComparison.OrdinalIgnoreCase) ? "true"
                : literal.Equals(ControlText.Get("QueryBuilderDefaultFalseText", FalseText), StringComparison.CurrentCultureIgnoreCase) || literal.Equals("false", StringComparison.OrdinalIgnoreCase) ? "false"
                : literal;
        }
        else if (field.Type == FilterFieldType.Choice && !field.Choices.Contains(literal))
        {
            literal = field.Choices.FirstOrDefault(c => c.Equals(literal, StringComparison.CurrentCultureIgnoreCase)) ?? literal;
        }

        return ValidValue(field, literal)
            ? literal
            : throw new NTAutomationException($"'{literal}' is not a value of the field '{field.Name}' ({field.Type}{(field.Choices.Count > 0 ? ": " + string.Join(", ", field.Choices) : "")})");
    }

    private Dictionary<string, object?> NTAutomationAdd(IReadOnlyDictionary<string, object?> arguments)
    {
        QueryGroup group = NTAutomationGroup(NTAutomation.Text(arguments, "group"), out string path);
        if (Fields.Count == 0)
        {
            throw new NTAutomationException("the query builder has no fields");
        }

        FilterField field = NTAutomation.Text(arguments, "field") is { } name ? NTAutomationField(name) : Fields[0];
        QueryOperator op = NTAutomation.Text(arguments, "operator") is { } spec ? NTAutomationOperator(field, spec) : QueryOperator.Equal;
        string value = NTAutomationValue(field, op, arguments.GetValueOrDefault("value"), DefaultValue(field));
        QueryRule rule = new(field.Name, op, value);
        NTAutomationEdit(() => group.Rules.Add(rule));
        return NTAutomationResult(path);
    }

    private Dictionary<string, object?> NTAutomationSet(IReadOnlyDictionary<string, object?> arguments)
    {
        (QueryGroup group, string path, int index) = NTAutomationCondition(arguments);
        QueryRule rule = group.Rules[index];
        FilterField? current = Fields.FirstOrDefault(f => f.Name == rule.Field);
        FilterField field = NTAutomation.Text(arguments, "field") is { } name ? NTAutomationField(name) : current ?? throw new NTAutomationException($"the condition's field '{rule.Field}' is unknown");
        bool sameType = current is not null && current.Type == field.Type && ReferenceEquals(current, field);
        QueryOperator op = NTAutomation.Text(arguments, "operator") is { } spec ? NTAutomationOperator(field, spec)
            : Operators(field.Type).Any(o => o.Key == rule.Operator.ToString()) ? rule.Operator : QueryOperator.Equal;
        string value = NTAutomationValue(field, op, arguments.GetValueOrDefault("value"), sameType && ValidValue(field, rule.Value) ? rule.Value : DefaultValue(field));

        // As the editors send it (ProcessEdit "rule"): the rule keeps its identity, one QueryChanged.
        NTAutomationEdit(() => ValidateRule(new QueryRule(field.Name, op, value)));
        int before = revision;
        ProcessEdit(revision, "rule", path == "root" ? "" : path, index, fieldName: field.Name, comparison: op.ToString(), literal: value);
        if (revision == before)
        {
            throw new NTAutomationException($"the condition {NTAutomation.Int(arguments, "condition")} was not changed");
        }

        return NTAutomationResult(path);
    }

    /// <summary>An edit of the model: a rejected one (MaxDepth, an invalid value) is reported.</summary>
    private void NTAutomationEdit(Action edit)
    {
        try
        {
            edit();
        }
        catch (ArgumentException ex)
        {
            throw new NTAutomationException(ex.Message);
        }
    }

    private Dictionary<string, object?> NTAutomationResult(string group) => new()
    {
        ["group"] = group,
        ["conditions"] = NTAutomationGroups().Sum(g => g.Group.Rules.Count),
        ["expression"] = ToExpression(),
    };
}
