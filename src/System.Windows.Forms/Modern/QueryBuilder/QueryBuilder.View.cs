// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text.RegularExpressions;
using System.Drawing;

namespace System.Windows.Forms;

// The view of the QueryBuilder: wisej.web.QueryBuilder.js / QueryBuilder.mixin.theme. Like the web widget, every model
// change rebuilds the editors: the group panels and the preview are painted, the editors are child controls (the
// ported ComboBox and TextBox, and painted QueryBuilderButton buttons). Editors send "edits" (ProcessEdit).
public partial class QueryBuilder
{
    private const int RowHeight = 28;
    private const int ButtonHeight = 26;

    private readonly record struct GroupPanel(Rectangle Bounds, bool Nested);

    private readonly record struct Caption(string Text, Rectangle Bounds);

    private WorkflowScrollBar _scrollBar = null!;
    private readonly List<GroupPanel> _panels = [];
    private readonly List<Caption> _captions = [];
    private readonly List<(Control Control, Rectangle Bounds)> _placed = [];
    private readonly Dictionary<Control, string> _focusKeys = [];
    private readonly HashSet<TextBox> _invalid = [];
    private Rectangle _preview;
    private string _previewText = "";
    private bool _rebuildPending;
    private bool _building;
    private int _tabIndex;

    private void InitializeView()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.SupportsTransparentBackColor | ControlStyles.UserPaint, true);
        _scrollBar = new WorkflowScrollBar(this);
        _scrollBar.ValueChanged += () =>
        {
            PlaceControls();
            Invalidate();
        };
        UpdateView();
    }

    /// <summary>The Wisej "Update()" (send the tree to the browser): rebuild the editors (deferred while an editor raises an event).</summary>
    private void UpdateView()
    {
        if (_scrollBar is null || IsDisposed)
        {
            return;
        }

        if (IsHandleCreated && !_building)
        {
            if (!_rebuildPending)
            {
                _rebuildPending = true;
                BeginInvoke(Rebuild);
            }
        }
        else if (!_building)
        {
            Rebuild();
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Colors (QueryBuilder.mixin.theme)
    // ---------------------------------------------------------------------------------------------------------

    internal static Color PrimaryColor => WorkflowDraw.C("QueryBuilder.Primary", "#4F46E5", "#7C7FF2");

    internal static Color SoftColor => WorkflowDraw.C("QueryBuilder.Soft", "#F8F9FF", WorkflowDraw.Mix(ModernTheme.System(KnownColor.Window), Color.White, 0.1f));

    internal static Color BorderColor => WorkflowDraw.C("QueryBuilder.Border", "#DCE1F5", "#3D4459");

    internal static Color MutedColor => WorkflowDraw.C("QueryBuilder.Muted", "#8592AC", "#8D99B3");

    internal static Color TextColor => WorkflowDraw.C("QueryBuilder.Text", "#17213A", "#E5E9F2");

    internal static Color BackgroundColor => WorkflowDraw.Surface("QueryBuilder.Background");

    internal static Color InvalidColor => WorkflowDraw.C("QueryBuilder.Invalid", "#D91D34", "#F87171");

    // ---------------------------------------------------------------------------------------------------------
    // Building
    // ---------------------------------------------------------------------------------------------------------

    private void Rebuild()
    {
        _rebuildPending = false;
        if (IsDisposed)
        {
            return;
        }

        _building = true;
        string? focusKey = null;
        foreach ((Control control, string key) in _focusKeys)
        {
            if (control.ContainsFocus)
            {
                focusKey = key;
            }
        }

        SuspendLayout();
        try
        {
            Control[] old = [.. Controls.Cast<Control>()];
            Controls.Clear();
            foreach (Control control in old)
            {
                control.Dispose();
            }

            _focusKeys.Clear();
            _invalid.Clear();
            int height = Build(ClientSize.Width);
            if (_scrollBar.SetContentHeight(height))
            {
                foreach (Control control in Controls.Cast<Control>().ToArray())
                {
                    control.Dispose();
                }

                Controls.Clear();
                _focusKeys.Clear();
                height = Build(ClientSize.Width);
                _scrollBar.SetContentHeight(height);
            }

            PlaceControls();
        }
        finally
        {
            ResumeLayout(false);
            _building = false;
        }

        if (focusKey is not null)
        {
            _focusKeys.FirstOrDefault(p => p.Value == focusKey).Key?.Focus();
        }

        Invalidate();
    }

    private int Build(int width)
    {
        _panels.Clear();
        _captions.Clear();
        _placed.Clear();
        _tabIndex = 0;
        int y = 8;
        int bodyWidth = Math.Max(120, width - 16);
        y += LayoutGroup(root, "", 0, 8, y, bodyWidth) + 10;
        _preview = Rectangle.Empty;
        if (ShowPreview)
        {
            string expression = ToExpression();
            _previewText = expression.Length > 0 ? expression : ControlText.Get("QueryBuilderDefaultNoRulesText", NoRulesText);
            int h = WorkflowDraw.Measure(_previewText, Font, bodyWidth - 24).Height + 24;
            _preview = new Rectangle(8, y, bodyWidth, h);
            y = _preview.Bottom + 10;
        }

        return y - 10 + 8;
    }

    private int LayoutGroup(QueryGroup group, string path, int depth, int x, int y, int width)
    {
        int panelIndex = _panels.Count;
        _panels.Add(default);
        int left = x + 14 + (depth > 0 ? 3 : 0);
        int inner = Math.Max(60, x + width - 14 - left);
        int top = y + 14;

        // Heading: ALL / ANY, the caption and the remove button of nested groups.
        int hx = left;
        foreach (QueryLogic logic in new[] { QueryLogic.And, QueryLogic.Or })
        {
            string text = logic == QueryLogic.And ? ControlText.Get("QueryBuilderDefaultAllText", AllText) : ControlText.Get("QueryBuilderDefaultAnyText", AnyText);
            QueryLogic target = logic;
            QueryBuilderButton button = AddButton(text, QueryBuilderButton.ButtonKind.Logic, () => Send("logic", path, logic: target.ToString()), $"logic:{path}:{logic}");
            button.Selected = group.Logic == logic;
            int w = WorkflowDraw.Measure(text, Font).Width + 20;
            Place(button, new Rectangle(hx, top, w, ButtonHeight));
            hx += w + 4;
        }

        int captionRight = left + inner;
        if (depth > 0)
        {
            string[] segments = path.Split('/');
            int index = int.Parse(segments[^1], CultureInfo.InvariantCulture);
            string parent = string.Join("/", segments[..^1]);
            QueryBuilderButton remove = AddButton("×", QueryBuilderButton.ButtonKind.Remove, () => Send("removeGroup", parent, index: index), $"removeGroup:{path}",
                ControlText.Get("QueryBuilderDefaultRemoveGroupText", RemoveGroupText));
            Place(remove, new Rectangle(left + inner - ButtonHeight, top, ButtonHeight, ButtonHeight));
            captionRight -= ButtonHeight + 4;
        }

        string caption = depth > 0 ? ControlText.Get("QueryBuilderDefaultNestedGroupText", NestedGroupText) : ControlText.Get("QueryBuilderDefaultGroupConditionText", GroupConditionText);
        _captions.Add(new Caption(caption, new Rectangle(hx + 5, top, Math.Max(0, captionRight - hx - 5), ButtonHeight)));
        int cy = top + ButtonHeight + 8;

        for (int i = 0; i < group.Rules.Count; i++)
        {
            LayoutRule(group.Rules[i], path, i, left, cy, inner);
            cy += RowHeight + 8;
        }

        for (int i = 0; i < group.Groups.Count; i++)
        {
            string child = path.Length > 0 ? path + "/" + i.ToString(CultureInfo.InvariantCulture) : i.ToString(CultureInfo.InvariantCulture);
            cy += LayoutGroup(group.Groups[i], child, depth + 1, left, cy, inner) + 8;
        }

        // Actions: + Rule, + Group.
        int ax = left;
        string addRule = ControlText.Get("QueryBuilderDefaultAddRuleText", AddRuleText);
        QueryBuilderButton rule = AddButton(addRule, QueryBuilderButton.ButtonKind.Action, () => Send("addRule", path), $"addRule:{path}");
        rule.Enabled = Fields.Count > 0;
        int rw = WorkflowDraw.Measure(addRule, Font).Width + 16;
        Place(rule, new Rectangle(ax, cy, rw, ButtonHeight));
        ax += rw + 8;
        string addGroup = ControlText.Get("QueryBuilderDefaultAddGroupText", AddGroupText);
        QueryBuilderButton nested = AddButton(addGroup, QueryBuilderButton.ButtonKind.Action, () => Send("addGroup", path), $"addGroup:{path}");
        nested.Enabled = depth < MaxDepth;
        Place(nested, new Rectangle(ax, cy, WorkflowDraw.Measure(addGroup, Font).Width + 16, ButtonHeight));
        cy += ButtonHeight;

        int height = cy + 14 - y;
        _panels[panelIndex] = new GroupPanel(new Rectangle(x, y, width, height), depth > 0);
        return height;
    }

    private static readonly string[] s_ordered = ["GreaterThan", "GreaterThanOrEqual", "LessThan", "LessThanOrEqual"];

    /// <summary>The comparisons of a field type (wisej.web.QueryBuilder.operators).</summary>
    private List<(string Key, string Text)> Operators(FilterFieldType type)
    {
        List<(string, string)> options =
        [
            ("Equal", ControlText.Get("QueryBuilderDefaultEqualText", EqualText)),
            ("NotEqual", ControlText.Get("QueryBuilderDefaultNotEqualText", NotEqualText)),
        ];
        if (type is FilterFieldType.Number or FilterFieldType.Date)
        {
            options.AddRange([(s_ordered[0], ">"), (s_ordered[1], "≥"), (s_ordered[2], "<"), (s_ordered[3], "≤")]);
        }

        if (type == FilterFieldType.Text)
        {
            options.AddRange([("Contains", ControlText.Get("QueryBuilderDefaultContainsText", ContainsText)), ("StartsWith", ControlText.Get("QueryBuilderDefaultStartsWithText", StartsWithText))]);
        }

        options.AddRange([("IsNull", ControlText.Get("QueryBuilderDefaultIsEmptyText", IsEmptyText)), ("IsNotNull", ControlText.Get("QueryBuilderDefaultIsNotEmptyText", IsNotEmptyText))]);
        return options;
    }

    private static string DefaultValue(FilterField field) => field.Type switch
    {
        FilterFieldType.Number => "0",
        FilterFieldType.Boolean => "false",
        FilterFieldType.Choice => field.Choices[0],
        FilterFieldType.Date => DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => "",
    };

    /// <summary>Whether a literal is valid for a field (wisej.web.QueryBuilder.validValue).</summary>
    internal static bool ValidValue(FilterField field, string value)
    {
        if (value is null || value.Length > 4096)
        {
            return false;
        }

        return field.Type switch
        {
            FilterFieldType.Number => Regex.IsMatch(value, @"^[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?$")
                && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number),
            FilterFieldType.Boolean => value is "true" or "false",
            FilterFieldType.Choice => field.Choices.Contains(value),
            FilterFieldType.Date => Regex.IsMatch(value, @"^\d{4}-\d{2}-\d{2}$") && !value.StartsWith("0000", StringComparison.Ordinal)
                && DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
            _ => true,
        };
    }

    private void LayoutRule(QueryRule rule, string path, int index, int x, int y, int width)
    {
        FilterField? field = Fields.FirstOrDefault(f => f.Name == rule.Field);
        if (field is null)
        {
            return;
        }

        string key = $"rule:{path}:{index}";
        void SendRule(string fieldName, string comparison, string literal) => Send("rule", path, index: index, fieldName: fieldName, comparison: comparison, literal: literal);

        List<(string Key, string Text)> fields = [.. Fields.Select(f => (f.Name, f.Text))];
        ComboBox fieldSelect = AddSelect(fields, rule.Field, name =>
        {
            FilterField selected = Fields.First(f => f.Name == name);
            SendRule(name, "Equal", DefaultValue(selected));
        }, key + ":field", ControlText.Get("QueryBuilderDefaultFieldAccessibleText", FieldAccessibleText));
        int fieldWidth = Math.Min(112, Math.Max(60, width / 4));
        Place(fieldSelect, new Rectangle(x, y, fieldWidth, RowHeight));

        ComboBox comparison = AddSelect(Operators(field.Type), rule.Operator.ToString(), op =>
            SendRule(rule.Field, op, rule.Value ?? DefaultValue(field)), key + ":operator", ControlText.Get("QueryBuilderDefaultComparisonAccessibleText", ComparisonAccessibleText));
        int operatorWidth = Math.Min(105, Math.Max(55, width / 4));
        Place(comparison, new Rectangle(x + fieldWidth + 8, y, operatorWidth, RowHeight));

        int editorX = x + fieldWidth + 8 + operatorWidth + 8;
        int editorWidth = Math.Max(50, x + width - ButtonHeight - 8 - editorX);
        string valueLabel = string.Format(CultureInfo.CurrentCulture, ControlText.Get("QueryBuilderDefaultValueAccessibleText", ValueAccessibleText), field.Text);
        if (rule.Operator is not (QueryOperator.IsNull or QueryOperator.IsNotNull))
        {
            Control editor;
            if (field.Type is FilterFieldType.Choice or FilterFieldType.Boolean)
            {
                List<(string, string)> choices = field.Type == FilterFieldType.Boolean
                    ? [("true", ControlText.Get("QueryBuilderDefaultTrueText", TrueText)), ("false", ControlText.Get("QueryBuilderDefaultFalseText", FalseText))]
                    : [.. field.Choices.Select(c => (c, c))];
                editor = AddSelect(choices, rule.Value, value => SendRule(rule.Field, rule.Operator.ToString(), value), key + ":value", valueLabel);
            }
            else
            {
                TextBox box = new()
                {
                    Text = rule.Value ?? "",
                    MaxLength = 4096,
                    TabIndex = ++_tabIndex,
                    AccessibleName = valueLabel,
                    PlaceholderText = field.Type == FilterFieldType.Date ? "yyyy-MM-dd" : "",
                };
                void Commit()
                {
                    if (_building || box.IsDisposed)
                    {
                        return;
                    }

                    string value = box.Text;
                    if (ValidValue(field, value) && value != rule.Value)
                    {
                        SendRule(rule.Field, rule.Operator.ToString(), value);
                    }
                }

                box.TextChanged += (s, e) =>
                {
                    bool valid = ValidValue(field, box.Text);
                    if (valid ? _invalid.Remove(box) : _invalid.Add(box))
                    {
                        Invalidate();
                    }
                };
                box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.Handled = e.SuppressKeyPress = true;
                        Commit();
                    }
                };
                box.Leave += (s, e) => Commit();
                Controls.Add(box);
                _focusKeys[box] = key + ":value";
                editor = box;
            }

            int editorHeight = editor is TextBox ? editor.Height : RowHeight;
            Place(editor, new Rectangle(editorX, y + (RowHeight - editorHeight) / 2, editorWidth, editorHeight));
        }

        QueryBuilderButton remove = AddButton("×", QueryBuilderButton.ButtonKind.Remove, () => Send("removeRule", path, index: index), key + ":remove",
            ControlText.Get("QueryBuilderDefaultRemoveRuleText", RemoveRuleText));
        Place(remove, new Rectangle(x + width - ButtonHeight, y + 1, ButtonHeight, ButtonHeight));
    }

    private QueryBuilderButton AddButton(string text, QueryBuilderButton.ButtonKind kind, Action action, string focusKey, string? label = null)
    {
        QueryBuilderButton button = new(kind) { Text = text, TabIndex = ++_tabIndex, AccessibleName = label ?? text };
        button.Activated += () =>
        {
            if (!_building)
            {
                action();
            }
        };
        Controls.Add(button);
        _focusKeys[button] = focusKey;
        return button;
    }

    private ComboBox AddSelect(List<(string Key, string Text)> options, string? selected, Action<string> changed, string focusKey, string label)
    {
        ComboBox select = new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            TabIndex = ++_tabIndex,
            AccessibleName = label,
        };
        foreach ((string _, string text) in options)
        {
            select.Items.Add(text);
        }

        select.SelectedIndex = options.FindIndex(o => o.Key == selected);
        select.SelectedIndexChanged += (s, e) =>
        {
            if (_building || select.SelectedIndex < 0)
            {
                return;
            }

            string key = options[select.SelectedIndex].Key;
            if (key != selected)
            {
                changed(key);
            }
        };
        Controls.Add(select);
        _focusKeys[select] = focusKey;
        return select;
    }

    private void Place(Control control, Rectangle content) => _placed.Add((control, content));

    private void Send(string action, string path, int index = 0, string? logic = null, string? fieldName = null, string? comparison = null, string? literal = null)
    {
        if (!Enabled)
        {
            return;
        }

        ProcessEdit(revision, action, path, index, logic, fieldName, comparison, literal);
    }

    /// <summary>Positions the editors (content coordinates minus the scroll offset).</summary>
    private void PlaceControls()
    {
        foreach ((Control control, Rectangle bounds) in _placed)
        {
            if (!control.IsDisposed)
            {
                control.Bounds = new Rectangle(bounds.X, bounds.Y - _scrollBar.Value, bounds.Width, bounds.Height);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Painting
    // ---------------------------------------------------------------------------------------------------------

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        Drawing.Drawing2D.GraphicsState saved = g.Save();
        g.TranslateTransform(0, -_scrollBar.Value);
        bool enabled = Enabled;
        Font font = Font;
        foreach (GroupPanel panel in _panels)
        {
            if (panel.Nested)
            {
                using SolidBrush soft = new(WorkflowDraw.Fade(SoftColor, enabled));
                g.FillRectangle(soft, panel.Bounds);
                using SolidBrush border = new(WorkflowDraw.Fade(BorderColor, enabled));
                g.FillRectangle(border, panel.Bounds.X, panel.Bounds.Y, 3, panel.Bounds.Height);
            }
            else
            {
                WorkflowDraw.Fill(g, WorkflowDraw.Fade(BackgroundColor, enabled), panel.Bounds, 9);
                WorkflowDraw.Stroke(g, WorkflowDraw.Fade(BorderColor, enabled), panel.Bounds, 9, 1);
            }
        }

        foreach (Caption caption in _captions)
        {
            WorkflowDraw.Text(g, caption.Text, font, caption.Bounds, WorkflowDraw.Fade(MutedColor, enabled));
        }

        if (!_preview.IsEmpty)
        {
            WorkflowDraw.Fill(g, WorkflowDraw.Fade(BackgroundColor, enabled), _preview, 6);
            WorkflowDraw.Stroke(g, WorkflowDraw.Fade(BorderColor, enabled), _preview, 6, 1, dashed: true);
            WorkflowDraw.Text(g, _previewText, font, Rectangle.Inflate(_preview, -12, -12), WorkflowDraw.Fade(MutedColor, enabled), WorkflowDraw.Wrap);
        }

        g.Restore(saved);
        foreach (TextBox box in _invalid)
        {
            if (!box.IsDisposed)
            {
                WorkflowDraw.Stroke(g, InvalidColor, Rectangle.Inflate(box.Bounds, 1, 1), 4, 1.5f);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------
    // Input and layout
    // ---------------------------------------------------------------------------------------------------------

    private int _lastWidth = -1;

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (ClientSize.Width != _lastWidth)
        {
            _lastWidth = ClientSize.Width;
            UpdateView();
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        UpdateView();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Rebuild();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (!_scrollBar.OnMouseWheel(e))
        {
            base.OnMouseWheel(e);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _scrollBar.OnMouseLeave();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            _scrollBar.OnCaptureLost();
        }

        base.OnMouseCaptureChanged(e);
    }

    /// <summary>Keeps the focused editor visible.</summary>
    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        e.Control!.GotFocus += OnEditorGotFocus;
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        e.Control!.GotFocus -= OnEditorGotFocus;
        base.OnControlRemoved(e);
    }

    private void OnEditorGotFocus(object? sender, EventArgs e)
    {
        foreach ((Control control, Rectangle bounds) in _placed)
        {
            if (ReferenceEquals(control, sender))
            {
                _scrollBar.EnsureVisible(bounds);
                break;
            }
        }
    }

    /// <summary>The editor with a focus key such as "addRule:" or "rule:0:1:value" (tests).</summary>
    internal Control? GetEditor(string key) => _focusKeys.FirstOrDefault(p => p.Value == key).Key;

    // ---------------------------------------------------------------------------------------------------------
    // Scroll bar (non-client area)
    // ---------------------------------------------------------------------------------------------------------

    internal override Padding NTNonClientPadding => _scrollBar?.Padding ?? Padding.Empty;

    internal override void NTPaintNonClient(Graphics g) => _scrollBar?.Paint(g);

    internal override void NTOnNonClientMouseMove(Point windowLocation) => _scrollBar.OnNonClientMouseMove(windowLocation);

    internal override void NTOnNonClientMouseDown(Point windowLocation, MouseButtons button, int clicks)
    {
        if (!_scrollBar.OnNonClientMouseDown(windowLocation, button))
        {
            base.NTOnNonClientMouseDown(windowLocation, button, clicks);
        }
    }

    internal override void NTOnNonClientMouseUp(Point windowLocation, MouseButtons button) => _scrollBar.OnNonClientMouseUp(windowLocation, button);

    internal override bool NTHandlesMouseWheel => _scrollBar?.Visible ?? false;

    internal override bool? NTCanScrollFurther(bool vertical, bool forward) => _scrollBar?.CanScrollFurther(vertical, forward) ?? false;

    internal override NTScrollArea? NTScrollArea => _scrollBar?.ScrollArea;

    internal override IEnumerable<(NTScrollBar Bar, Point Origin)> NTDragBars => _scrollBar?.DragBars ?? [];
}

/// <summary>The painted buttons of the QueryBuilder: ALL/ANY toggles, "+ Rule"/"+ Group" actions and × removes.</summary>
internal sealed class QueryBuilderButton : Control
{
    internal enum ButtonKind
    {
        Action,
        Logic,
        Remove,
    }

    private readonly ButtonKind _kind;
    private bool _hot;
    private bool _pressed;
    private bool _selected;

    internal QueryBuilderButton(ButtonKind kind)
    {
        _kind = kind;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint
            | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.StandardClick | ControlStyles.StandardDoubleClick, false);
        BackColor = Color.Transparent;
        TabStop = true;
    }

    internal event Action? Activated;

    internal bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        WorkflowDraw.Prepare(g);
        bool enabled = Enabled && (Parent?.Enabled ?? true);
        Color primary = QueryBuilder.PrimaryColor;
        RectangleF r = new(0, 0, Width, Height);
        bool focus = Focused && ShowFocusCues;
        switch (_kind)
        {
            case ButtonKind.Logic:
                Color back = _selected ? primary : QueryBuilder.BackgroundColor;
                if (_hot && !_selected)
                {
                    back = QueryBuilder.SoftColor;
                }

                if (_pressed)
                {
                    back = WorkflowDraw.Mix(back, Color.Black, 0.1f);
                }

                WorkflowDraw.Fill(g, WorkflowDraw.Fade(back, enabled), r, 5);
                WorkflowDraw.Stroke(g, WorkflowDraw.Fade(primary, enabled), r, 5, focus ? 2 : 1);
                WorkflowDraw.Text(g, Text, Font, ClientRectangle, WorkflowDraw.Fade(_selected ? Color.White : primary, enabled), WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
                break;
            default:
                if (_hot || _pressed)
                {
                    WorkflowDraw.Fill(g, _pressed ? WorkflowDraw.Mix(QueryBuilder.SoftColor, primary, 0.12f) : WorkflowDraw.Mix(QueryBuilder.SoftColor, primary, 0.05f), r, 4);
                }

                if (focus)
                {
                    WorkflowDraw.Stroke(g, primary, r, 4, 1);
                }

                Color fore = WorkflowDraw.Fade(_kind == ButtonKind.Remove ? QueryBuilder.MutedColor : primary, enabled);
                if (_kind == ButtonKind.Remove)
                {
                    WorkflowDraw.Cross(g, fore, RectangleF.Inflate(r, -6, -6), 1.5f);
                }
                else
                {
                    WorkflowDraw.Text(g, Text, Font, ClientRectangle, fore, WorkflowDraw.SingleLine | TextFormatFlags.HorizontalCenter);
                }

                break;
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hot = true;
        Cursor = Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hot = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Focus();
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left && _pressed)
        {
            _pressed = false;
            Invalidate();
            if (ClientRectangle.Contains(e.Location))
            {
                Activate();
            }
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space && e.Modifiers == Keys.None)
        {
            e.Handled = true;
            Activate();
        }
    }

    protected override bool IsInputKey(Keys keyData) => (keyData & Keys.KeyCode) == Keys.Enter || base.IsInputKey(keyData);

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    private void Activate()
    {
        if (Enabled)
        {
            OnClick(EventArgs.Empty);
            Activated?.Invoke();
        }
    }
}
