// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace System.Windows.Forms
{
    /// <summary>
    /// Edits nested, typed AND/OR query rules with an optional expression preview.
    /// </summary>
    /// <remarks>
    /// Fields use the reusable FilterField model. All accepted edits are validated on the
    /// server. The expression is a display DSL, not executable SQL. Translate the model to
    /// parameterized queries in application code. Root depth is zero; MaxDepth counts child levels.
    /// </remarks>
    /// <example>
    /// <code>
    /// <![CDATA[
    ///    var builder = new QueryBuilder { Dock = DockStyle.Fill };
    ///    builder.Fields.Add(new FilterField("CPU", "CPU", FilterFieldType.Number));
    ///    builder.Root.Rules.Add(new QueryRule("CPU", QueryOperator.GreaterThan, "80"));
    ///    builder.QueryChanged += (sender, e) => Console.WriteLine(builder.ToExpression());
    ///    Controls.Add(builder);
    /// ]]>
    /// </code>
    /// </example>
    [ToolboxItem(true)]
    [DefaultProperty(nameof(Root)), DefaultEvent(nameof(QueryChanged))]
    [Description("Edits nested AND/OR rule groups with typed field values.")]
    [Category("Modern")]
    public partial class QueryBuilder : Control
    {
        private static readonly object s_queryChangedEvent = new();
        private static readonly object s_ruleAddedEvent = new();
        private static readonly object s_ruleRemovedEvent = new();

        #region Constructors

        /// <summary>
        /// Creates an empty AND query with up to three nested group levels.
        /// </summary>
        public QueryBuilder()
        {
            Fields = new FilterFieldCollection { Validate = () => ValidateTree(root), Changed = ModelChanged };
            Attach();
            InitializeView();
        }

        #endregion

        #region Events

        /// <summary>
        /// Occurs after an accepted query or field metadata change.
        /// </summary>
        [Category("Property Changed"), Description("Occurs after the accepted query or field metadata changes.")]
        public event EventHandler QueryChanged
        {
            add => Events.AddHandler(s_queryChangedEvent, value);
            remove => Events.RemoveHandler(s_queryChangedEvent, value);
        }

        /// <summary>
        /// Raises the QueryChanged event.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnQueryChanged(EventArgs e) =>
            ((EventHandler)Events[s_queryChangedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs for each rule entering the query, including rules in a newly added group.
        /// </summary>
        [Category("Action"), Description("Occurs when a rule enters the query tree.")]
        public event EventHandler<QueryRuleEventArgs> RuleAdded
        {
            add => Events.AddHandler(s_ruleAddedEvent, value);
            remove => Events.RemoveHandler(s_ruleAddedEvent, value);
        }

        /// <summary>
        /// Raises the RuleAdded event.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnRuleAdded(QueryRuleEventArgs e) =>
            ((EventHandler<QueryRuleEventArgs>)Events[s_ruleAddedEvent])?.Invoke(this, e);

        /// <summary>
        /// Occurs for each rule leaving the query, including rules in a removed group.
        /// </summary>
        [Category("Action"), Description("Occurs when a rule leaves the query tree.")]
        public event EventHandler<QueryRuleEventArgs> RuleRemoved
        {
            add => Events.AddHandler(s_ruleRemovedEvent, value);
            remove => Events.RemoveHandler(s_ruleRemovedEvent, value);
        }

        /// <summary>
        /// Raises the RuleRemoved event.
        /// </summary>
        /// <param name="e">Event data.</param>
        protected virtual void OnRuleRemoved(QueryRuleEventArgs e) =>
            ((EventHandler<QueryRuleEventArgs>)Events[s_ruleRemovedEvent])?.Invoke(this, e);

        #endregion

        #region Properties

        /// <summary>
        /// Gets the shared field metadata. Removing a field used by a rule is rejected.
        /// </summary>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("Reusable field definitions available in the query editor.")]
        public FilterFieldCollection Fields { get; }

        /// <summary>
        /// Gets or sets the live query tree.
        /// </summary>
        /// <remarks>
        /// Attached edits notify automatically. Invalid assignments and edits are rolled back.
        /// A group or rule cannot be shared between trees or occur twice in a tree. Replacing
        /// Root raises RuleRemoved for old rules and RuleAdded for new rules before QueryChanged.
        /// </remarks>
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Content), Category("Data"), Description("The live, validated root query group.")]
        [Design.DesignerActionList]
        public QueryGroup Root
        {
            get => root;
            set
            {
                if (value == null)
                    throw new ArgumentNullException(nameof(value));
                if (ReferenceEquals(root, value)) return;
                ValidateTree(value);
                root = value;
                ModelChanged();
            }
        }

        /// <summary>
        /// Gets or sets the maximum child-group depth, from zero to sixteen. The root has depth zero.
        /// </summary>
        [DefaultValue(3), Category("Behavior"), Description("Maximum nested child-group depth; the root has depth zero.")]
        public int MaxDepth
        {
            get => maxDepth;
            set
            {
                if (value < 0 || value > 16) throw new ArgumentOutOfRangeException(nameof(value));
                if (maxDepth == value) return;
                int old = maxDepth;
                maxDepth = value;
                try { ValidateTree(root); } catch { maxDepth = old; throw; }
                revision++;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets whether to display the read-only expression preview.
        /// </summary>
        [DefaultValue(true), Category("Appearance"), Description("Shows the read-only expression preview.")]
        public bool ShowPreview
        {
            get => showPreview;
            set { if (showPreview != value) { showPreview = value; UpdateView(); } }
        }

        /// <inheritdoc />
        protected override Size DefaultSize => new Size(520, 360);

        /// <summary>
        /// Gets or sets the localized override for the "ALL" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “ALL”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string AllText
        {
            get => allText;
            set
            {
                if (allText == value) return;
                allText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "ANY" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “ANY”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string AnyText
        {
            get => anyText;
            set
            {
                if (anyText == value) return;
                anyText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "of the following are true" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “of the following are true”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string GroupConditionText
        {
            get => groupConditionText;
            set
            {
                if (groupConditionText == value) return;
                groupConditionText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "nested group" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “nested group”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string NestedGroupText
        {
            get => nestedGroupText;
            set
            {
                if (nestedGroupText == value) return;
                nestedGroupText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "No rules" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “No rules”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string NoRulesText
        {
            get => noRulesText;
            set
            {
                if (noRulesText == value) return;
                noRulesText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "+ Rule" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “+ Rule”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string AddRuleText
        {
            get => addRuleText;
            set
            {
                if (addRuleText == value) return;
                addRuleText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "+ Group" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “+ Group”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string AddGroupText
        {
            get => addGroupText;
            set
            {
                if (addGroupText == value) return;
                addGroupText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "is" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “is”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string EqualText
        {
            get => equalText;
            set
            {
                if (equalText == value) return;
                equalText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "is not" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “is not”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string NotEqualText
        {
            get => notEqualText;
            set
            {
                if (notEqualText == value) return;
                notEqualText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "contains" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “contains”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ContainsText
        {
            get => containsText;
            set
            {
                if (containsText == value) return;
                containsText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "starts with" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “starts with”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string StartsWithText
        {
            get => startsWithText;
            set
            {
                if (startsWithText == value) return;
                startsWithText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "is empty" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “is empty”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string IsEmptyText
        {
            get => isEmptyText;
            set
            {
                if (isEmptyText == value) return;
                isEmptyText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "is not empty" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “is not empty”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string IsNotEmptyText
        {
            get => isNotEmptyText;
            set
            {
                if (isNotEmptyText == value) return;
                isNotEmptyText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "true" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “true”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string TrueText
        {
            get => trueText;
            set
            {
                if (trueText == value) return;
                trueText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "false" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “false”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string FalseText
        {
            get => falseText;
            set
            {
                if (falseText == value) return;
                falseText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Field" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Field”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string FieldAccessibleText
        {
            get => fieldAccessibleText;
            set
            {
                if (fieldAccessibleText == value) return;
                fieldAccessibleText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Comparison" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Comparison”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ComparisonAccessibleText
        {
            get => comparisonAccessibleText;
            set
            {
                if (comparisonAccessibleText == value) return;
                comparisonAccessibleText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "{0} value" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// {0} is the field caption. Literal braces can be written as <c>{{</c> and <c>}}</c>.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “{0} value”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string ValueAccessibleText
        {
            get => valueAccessibleText;
            set
            {
                if (valueAccessibleText == value) return;
                valueAccessibleText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Remove group" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Remove group”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string RemoveGroupText
        {
            get => removeGroupText;
            set
            {
                if (removeGroupText == value) return;
                removeGroupText = value;
                UpdateView();
            }
        }

        /// <summary>
        /// Gets or sets the localized override for the "Remove rule" text.
        /// </summary>
        /// <remarks>
        /// The default is null, which selects the built-in translation for the current UI culture.
        /// The getter returns the configured override. An empty string suppresses the text without changing the operation.
        /// </remarks>
        [DefaultValue(null), Localizable(true), Category("Appearance"), Description("Overrides the built-in caption “Remove rule”. Null selects the current UI culture; an empty string suppresses the caption.")]
        public string RemoveRuleText
        {
            get => removeRuleText;
            set
            {
                if (removeRuleText == value) return;
                removeRuleText = value;
                UpdateView();
            }
        }

        #endregion

        #region Methods

        /// <summary>
        /// Formats the query as a human-readable expression, omitting empty groups.
        /// </summary>
        /// <remarks>
        /// Field keys are bracketed with closing brackets escaped by doubling. Text, choice,
        /// and date literals are single-quoted with quotes doubled. Numeric and boolean literals
        /// are invariant. CONTAINS and STARTS WITH are display operators. An empty query returns
        /// an empty string. This is not a SQL, LINQ, or executable expression generator.
        /// </remarks>
        /// <returns>The display expression.</returns>
        public string ToExpression() => Expression(root);

        /// <summary>
        /// Serializes the rule tree using stable field keys and invariant string literals.
        /// </summary>
        /// <returns>A JSON object with logic, rules, and groups arrays; metadata is not included.</returns>
        public string ToJson() => JsonSerializer.Serialize(Snapshot(root));

        /// <summary>
        /// Atomically replaces the query with a validated JSON tree.
        /// </summary>
        /// <remarks>
        /// Configure Fields before importing. Unknown fields, invalid operators and literals,
        /// extra properties, more than 512 nodes, and excess nesting are rejected. The existing
        /// query is preserved on failure. Payloads are limited to 1 MB of characters.
        /// </remarks>
        /// <example>
        /// <code>
        /// <![CDATA[
        ///    string savedQuery = builder.ToJson();
        ///    builder.FromJson(savedQuery);
        /// ]]>
        /// </code>
        /// </example>
        /// <param name="json">JSON previously produced by ToJson, or the equivalent documented structure.</param>
        public void FromJson(string json)
        {
            if (json == null || json.Length > 1048576) throw new ArgumentException("Invalid query JSON size.", nameof(json));
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 64 });
            int count = 0;
            Root = ParseGroup(document.RootElement, 0, ref count);
        }

        #endregion

        #region Implementation

        private string allText;
        private string anyText;
        private string groupConditionText;
        private string nestedGroupText;
        private string noRulesText;
        private string addRuleText;
        private string addGroupText;
        private string equalText;
        private string notEqualText;
        private string containsText;
        private string startsWithText;
        private string isEmptyText;
        private string isNotEmptyText;
        private string trueText;
        private string falseText;
        private string fieldAccessibleText;
        private string comparisonAccessibleText;
        private string valueAccessibleText;
        private string removeGroupText;
        private string removeRuleText;

        private QueryGroup root = new QueryGroup();
        private int maxDepth = 3;
        private bool showPreview = true;
        private int revision;
        private readonly HashSet<QueryGroup> attachedGroups = new HashSet<QueryGroup>();
        private readonly HashSet<QueryRule> attachedRules = new HashSet<QueryRule>();

        private void ValidateTree(QueryGroup candidate)
        {
            var seen = new HashSet<object>();
            void Visit(QueryGroup group, int depth)
            {
                if (depth > MaxDepth || !seen.Add(group) || seen.Count > 512 || (group.Owner != null && group.Owner != this))
                    throw new ArgumentException("The query exceeds MaxDepth, contains a cycle, or shares a node.");
                if (!group.Logic.IsDefined()) throw new ArgumentException("Invalid group logic.");
                foreach (var rule in group.Rules)
                {
                    if (!seen.Add(rule) || seen.Count > 512 || (rule.Owner != null && rule.Owner != this)) throw new ArgumentException("Rules cannot be shared; at most 512 nodes are allowed.");
                    ValidateRule(rule);
                }
                foreach (var child in group.Groups) Visit(child, depth + 1);
            }
            Visit(candidate, 0);
        }

        private void ValidateRule(QueryRule rule)
        {
            var field = Fields.FirstOrDefault(f => f.Name == rule.Field) ?? throw new ArgumentException("Unknown query field: " + rule.Field);
            if (!rule.Operator.IsDefined()) throw new ArgumentException("Unknown comparison.");
            bool ordered = rule.Operator >= QueryOperator.GreaterThan && rule.Operator <= QueryOperator.LessThanOrEqual;
            bool text = rule.Operator == QueryOperator.Contains || rule.Operator == QueryOperator.StartsWith;
            if (ordered && field.Type != FilterFieldType.Number && field.Type != FilterFieldType.Date) throw new ArgumentException("Ordered comparisons require a number or date field.");
            if (text && field.Type != FilterFieldType.Text) throw new ArgumentException("Text comparisons require a text field.");
            if (rule.Operator == QueryOperator.IsNull || rule.Operator == QueryOperator.IsNotNull) return;
            if (rule.Value == null || rule.Value.Length > 4096) throw new ArgumentException("A literal must contain at most 4096 characters.");
            bool valid = field.Type switch
            {
                FilterFieldType.Number => double.TryParse(rule.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && number.IsFinite(),
                FilterFieldType.Date => DateTime.TryParseExact(rule.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
                FilterFieldType.Boolean => rule.Value == "true" || rule.Value == "false",
                FilterFieldType.Choice => field.Choices.Contains(rule.Value),
                _ => true
            };
            if (!valid) throw new ArgumentException("The literal does not match the field type or choices.");
        }

        private void Attach()
        {
            foreach (var group in attachedGroups) { group.Validate = null; group.Changed = null; group.Owner = null; }
            foreach (var rule in attachedRules) { rule.Validate = null; rule.Changed = null; rule.Owner = null; }
            attachedGroups.Clear();
            attachedRules.Clear();
            void Visit(QueryGroup group)
            {
                attachedGroups.Add(group);
                group.Owner = this;
                group.Validate = () => ValidateTree(root);
                group.Changed = ModelChanged;
                foreach (var rule in group.Rules)
                {
                    attachedRules.Add(rule);
                    rule.Owner = this;
                    rule.Validate = () => ValidateTree(root);
                    rule.Changed = ModelChanged;
                }
                foreach (var child in group.Groups) Visit(child);
            }
            Visit(root);
        }

        private void ModelChanged()
        {
            var old = attachedRules.ToArray();
            Attach();
            var removed = old.Where(r => !attachedRules.Contains(r)).ToArray();
            var added = attachedRules.Where(r => !old.Contains(r)).ToArray();
            revision++;
            UpdateView();
            foreach (var rule in removed) OnRuleRemoved(new QueryRuleEventArgs(rule));
            foreach (var rule in added) OnRuleAdded(new QueryRuleEventArgs(rule));
            OnQueryChanged(EventArgs.Empty);
        }

        private static object Snapshot(QueryGroup group) => new
        {
            logic = group.Logic.ToString(),
            rules = group.Rules.Select(r => new { field = r.Field, @operator = r.Operator.ToString(), value = r.Value }).ToArray(),
            groups = group.Groups.Select(Snapshot).ToArray()
        };

        private QueryGroup ParseGroup(JsonElement node, int depth, ref int count)
        {
            if (depth > MaxDepth || ++count > 512) throw new ArgumentException("Query limits exceeded.");
            CheckKeys(node, "logic", "rules", "groups");
            if (!Enum.TryParse<QueryLogic>(node.GetProperty("logic").GetString(), false, out var logic) || !logic.IsDefined()) throw new ArgumentException("Invalid logic.");
            var group = new QueryGroup { Logic = logic };
            foreach (var item in node.GetProperty("rules").EnumerateArray())
            {
                if (++count > 512) throw new ArgumentException("Query limits exceeded.");
                CheckKeys(item, "field", "operator", "value");
                if (!Enum.TryParse<QueryOperator>(item.GetProperty("operator").GetString(), false, out var op) || !op.IsDefined()) throw new ArgumentException("Invalid operator.");
                group.Rules.Add(new QueryRule(item.GetProperty("field").GetString(), op, item.GetProperty("value").GetString()));
            }
            foreach (var child in node.GetProperty("groups").EnumerateArray()) group.Groups.Add(ParseGroup(child, depth + 1, ref count));
            return group;
        }

        private static void CheckKeys(JsonElement node, params string[] keys)
        {
            if (node.ValueKind != JsonValueKind.Object) throw new ArgumentException("Expected an object.");
            var names = node.EnumerateObject().Select(x => x.Name).ToArray();
            if (names.Length != keys.Length || names.Distinct().Count() != keys.Length || names.Except(keys).Any()) throw new ArgumentException("Unexpected or missing query property.");
        }

        private string Expression(QueryGroup group)
        {
            var parts = group.Rules.Select(r =>
            {
                string field = "[" + r.Field.Replace("]", "]]") + "]";
                string op = r.Operator switch { QueryOperator.Equal => "=", QueryOperator.NotEqual => "!=", QueryOperator.GreaterThan => ">", QueryOperator.GreaterThanOrEqual => ">=", QueryOperator.LessThan => "<", QueryOperator.LessThanOrEqual => "<=", QueryOperator.Contains => "CONTAINS", QueryOperator.StartsWith => "STARTS WITH", QueryOperator.IsNull => "IS NULL", _ => "IS NOT NULL" };
                if (r.Operator == QueryOperator.IsNull || r.Operator == QueryOperator.IsNotNull) return field + " " + op;
                var type = Fields.First(f => f.Name == r.Field).Type;
                string literal = type == FilterFieldType.Number || type == FilterFieldType.Boolean ? r.Value : "'" + r.Value.Replace("'", "''") + "'";
                return field + " " + op + " " + literal;
            }).Concat(group.Groups.Select(Expression).Where(s => s.Length > 0)).ToArray();
            return parts.Length == 0 ? "" : "(" + string.Join(group.Logic == QueryLogic.And ? " AND " : " OR ", parts) + ")";
        }

        private QueryGroup ResolveGroup(string path)
        {
            var group = root;
            if (string.IsNullOrEmpty(path)) return group;
            var segments = path.Split('/');
            if (segments.Length > MaxDepth) throw new ArgumentException("Invalid group path.");
            foreach (string segment in segments)
            {
                if (!int.TryParse(segment, NumberStyles.None, CultureInfo.InvariantCulture, out int index) || index < 0 || index >= group.Groups.Count) throw new ArgumentException("Invalid group path.");
                group = group.Groups[index];
            }
            return group;
        }

        // The web widget's "edit" event, sent by the editors of the view (Send).
        private void ProcessEdit(int version, string action, string path, int index = 0, string logic = null, string fieldName = null, string comparison = null, string literal = null)
        {
            if (!Enabled) return;
            try
            {
                if (version != revision) { UpdateView(); return; }
                var group = ResolveGroup(path);
                switch (action)
                {
                    case "logic":
                        if (!Enum.TryParse<QueryLogic>(logic, false, out var parsedLogic)) throw new ArgumentException("Invalid logic.");
                        group.Logic = parsedLogic; break;
                    case "addGroup": group.Groups.Add(new QueryGroup()); break;
                    case "removeGroup": if (index < 0 || index >= group.Groups.Count) throw new ArgumentException("Invalid item index."); group.Groups.RemoveAt(index); break;
                    case "removeRule": if (index < 0 || index >= group.Rules.Count) throw new ArgumentException("Invalid item index."); group.Rules.RemoveAt(index); break;
                    case "addRule":
                        if (Fields.Count == 0) return;
                        var field = Fields[0];
                        string initial = field.Type switch { FilterFieldType.Number => "0", FilterFieldType.Boolean => "false", FilterFieldType.Date => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), FilterFieldType.Choice => field.Choices[0], _ => "" };
                        group.Rules.Add(new QueryRule(field.Name, QueryOperator.Equal, initial)); break;
                    case "rule":
                        if (!Enum.TryParse<QueryOperator>(comparison, false, out var op)) throw new ArgumentException("Invalid operator.");
                        if (index < 0 || index >= group.Rules.Count) throw new ArgumentException("Invalid item index.");
                        var replacement = new QueryRule(fieldName, op, literal);
                        ValidateRule(replacement);
                        // Preserve identity and emit one QueryChanged for an edit, not remove/add events.
                        var existing = group.Rules[index];
                        existing.Validate = null;
                        existing.Changed = null;
                        existing.Field = replacement.Field;
                        existing.Operator = replacement.Operator;
                        existing.Value = replacement.Value;
                        ModelChanged(); break;
                }
            }
            catch (Exception error) when (error is ArgumentException || error is InvalidCastException || error is FormatException || error is OverflowException)
            {
                // Re-send the accepted tree when client input is stale or invalid.
                UpdateView();
            }
        }

        /// <inheritdoc />
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var group in attachedGroups) { group.Validate = null; group.Changed = null; group.Owner = null; }
                foreach (var rule in attachedRules) { rule.Validate = null; rule.Changed = null; rule.Owner = null; }
                attachedGroups.Clear();
                attachedRules.Clear();
                Fields.Validate = null;
                Fields.Changed = null;
            }
            base.Dispose(disposing);
        }

        #endregion


    }
}
