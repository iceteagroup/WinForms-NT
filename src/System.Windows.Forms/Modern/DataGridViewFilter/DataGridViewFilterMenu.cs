// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Globalization;

namespace System.Windows.Forms;

/// <summary>
///  The filter menu of a column: a condition, and the values of the column with their counts to choose from. The values
///  are those that the other columns' filters let through.
/// </summary>
[ToolboxItem(false), DesignTimeVisible(false)]
internal sealed class DataGridViewFilterMenu : ToolStripDropDown
{
    private const int SearchedFrom = 9;
    private const int ShownValues = 9;

    private sealed record Choice(FilterOperator Operator, string Text)
    {
        public override string ToString() => Text;
    }

    private readonly DataGridView _grid;
    private readonly DataGridViewFilterReader _reader;
    private readonly List<FilterValue> _values;
    private readonly MenuPanel _panel;
    private readonly ComboBox? _operator;
    private readonly TextBox? _operand, _to;
    private readonly TextBox? _search;
    private readonly Timer _typing;
    private readonly CheckBox _all;
    private readonly ValueList _list;
    private readonly Button _clear, _ok, _cancel;
    private List<FilterValue> _shown;

    internal DataGridViewFilterMenu(DataGridView grid, DataGridViewColumn column)
    {
        (_grid, Column) = (grid, column);
        _reader = new DataGridViewFilterReader(grid, column);
        _values = _shown = grid.NTFilterValues(column, _reader);
        DataGridViewColumnFilter? filter = grid.NTFilterOf(column);

        Font = grid.Font;
        RightToLeft = grid.RightToLeft;
        AccessibleName = DataGridView.NTFilterName(column);
        _panel = new MenuPanel(this) { Font = grid.Font, AccessibleName = AccessibleName, BackColor = Color.Transparent };

        if (_reader.Kind != FilterKind.Boolean)
        {
            FilterCondition? condition = FilterCondition.Parse(filter?.Condition, _reader.Kind, _reader.Culture);
            List<Choice> choices = [.. Operators(_reader.Kind).Select(o => new Choice(o, Text(o.ToString())))];
            FilterOperator chosen = condition?.Operator ?? choices[0].Operator;
            if (choices.All(c => c.Operator != chosen))
            {
                choices.Add(new Choice(chosen, Text(chosen.ToString())));
            }

            _operator = new ComboBox { Name = "condition", DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = Text("ConditionText"), MaxDropDownItems = choices.Count };
            _operator.Items.AddRange([.. choices]);
            _operator.SelectedIndex = choices.FindIndex(c => c.Operator == chosen);
            _operand = Box("value", "ValueText", condition?.Text);
            _to = Box("to", "ToText", condition?.To);
            _operator.SelectedIndexChanged += (sender, e) => Arrange();
            _panel.Controls.AddRange(_operator, _operand, _to);
        }

        _typing = new Timer { Interval = 150 };
        _typing.Tick += (sender, e) => Search();
        if (_values.Count >= SearchedFrom)
        {
            _search = Box("search", "SearchPlaceholder", "");
            _search.NTShowsPlaceholderWithFocus = true;
            _search.TextChanged += (sender, e) =>
            {
                _typing.Stop();
                _typing.Start();
            };
            _panel.Controls.Add(_search);
        }

        _all = new CheckBox { Name = "all", Text = Text("AllText"), AutoCheck = false, ThreeState = true, BackColor = Color.Transparent };
        _all.Click += (sender, e) => CheckAll(_all.CheckState != CheckState.Checked);
        _list = new ValueList(this) { Name = "values", AccessibleName = Text("ValuesText") };
        _clear = new Button { Name = "clear", Text = Text("ClearText"), Enabled = filter is not null };
        _clear.Click += (sender, e) =>
        {
            Close();
            grid.NTSetFilter(column, "", null);
        };
        _ok = new Button { Name = "ok", Text = Text("OkText") };
        _ok.Click += (sender, e) => Accept();
        _cancel = new Button { Name = "cancel", Text = Text("CancelText") };
        _cancel.Click += (sender, e) => Close();
        _panel.Controls.AddRange(_all, _list, _clear, _ok, _cancel);
        _list.ShowValues(_shown);
        UpdateAll();
        Arrange();

        Padding = Padding.Empty;
        Items.Add(new ToolStripControlHost(_panel) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = _panel.Size });
    }

    internal DataGridViewColumn Column { get; }

    /// <summary>The lines of the list, those that the search found.</summary>
    internal IReadOnlyList<FilterValue> ShownValueLines => _shown;

    /// <summary>A control of the menu by its name (tests, automation).</summary>
    internal Control? Part(string name) => _panel.Controls[name];

    private FilterOperator Chosen => ((Choice)_operator!.SelectedItem!).Operator;

    private static new string Text(string name) => DataGridView.NTFilterText(name);

    private static FilterOperator[] Operators(FilterKind kind) => kind == FilterKind.Text
        ? [FilterOperator.Contains, FilterOperator.NotContains, FilterOperator.StartsWith, FilterOperator.EndsWith, FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.Blank, FilterOperator.NotBlank]
        : [FilterOperator.Equal, FilterOperator.NotEqual, FilterOperator.Greater, FilterOperator.GreaterOrEqual, FilterOperator.Less, FilterOperator.LessOrEqual, FilterOperator.Between, FilterOperator.Blank, FilterOperator.NotBlank];

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Typing searches the values at once; without a search box the list has the focus.
        ((Control?)_search ?? _list).Focus();
    }

    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        _typing.Stop();
        bool hadFocus = ContainsFocus;
        base.OnClosed(e);
        if (hadFocus && _grid.CanFocus)
        {
            _grid.Focus();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _typing.Dispose();
        }

        base.Dispose(disposing);
    }

    private static TextBox Box(string name, string text, string? value)
        => new() { Name = name, Text = value ?? "", PlaceholderText = Text(text), AccessibleName = Text(text) };

    private int Units(int value) => _grid.LogicalToDeviceUnits(value);

    /// <summary>Places the controls one below the other; the condition decides which of its values there are.</summary>
    private void Arrange()
    {
        int padding = Units(10), gap = Units(6), y = padding;
        int buttonHeight = Math.Max(Units(25), _ok.GetPreferredSize(Size.Empty).Height);
        int Width(Button button) => Math.Max(Units(64), button.GetPreferredSize(Size.Empty).Width + Units(8));
        int width = Math.Max(Units(240), Width(_clear) + Width(_ok) + Width(_cancel) + (4 * gap));

        _panel.SuspendLayout();
        if (_operator is not null)
        {
            FilterOperator chosen = Chosen;
            Row(_operator, _operator.PreferredHeight);
            _operand!.Visible = chosen is not (FilterOperator.Blank or FilterOperator.NotBlank);
            _to!.Visible = chosen == FilterOperator.Between;
            if (_operand.Visible)
            {
                Row(_operand, _operand.PreferredHeight);
            }

            if (_to.Visible)
            {
                Row(_to, _to.PreferredHeight);
            }

            y += gap;
        }

        if (_search is not null)
        {
            Row(_search, _search.PreferredHeight);
        }

        Row(_all, _all.GetPreferredSize(Size.Empty).Height);
        Row(_list, (_list.RowTemplate.Height * Math.Clamp(_values.Count, 2, ShownValues)) + Units(2));
        y += Units(2);
        Place(_clear, padding, Width(_clear));
        Place(_cancel, padding + width - Width(_cancel), Width(_cancel));
        Place(_ok, padding + width - Width(_cancel) - gap - Width(_ok), Width(_ok));
        // As the eye goes over them.
        (_clear.TabIndex, _ok.TabIndex, _cancel.TabIndex) = (20, 21, 22);
        _panel.Size = new Size(width + (2 * padding), y + buttonHeight + padding);
        _panel.ResumeLayout(performLayout: true);
        if (Items.Count > 0)
        {
            Items[0].Size = _panel.Size;
        }

        void Row(Control control, int height)
        {
            control.Bounds = new Rectangle(padding, y, width, height);
            y += height + gap;
        }

        void Place(Button button, int x, int buttonWidth)
            => button.Bounds = new Rectangle(_grid.RightToLeft == RightToLeft.Yes ? width + (2 * padding) - x - buttonWidth : x, y, buttonWidth, buttonHeight);
    }

    private void Search()
    {
        _typing.Stop();
        string text = _search!.Text.Trim();
        CompareInfo compare = _reader.Culture.CompareInfo;
        _shown = text.Length == 0 ? _values : [.. _values.Where(v => FilterValues.Contains(v.Text, text, compare))];
        _list.ShowValues(_shown);
        UpdateAll();
    }

    private void CheckAll(bool value)
    {
        foreach (FilterValue line in _shown)
        {
            line.IsChecked = value;
        }

        _list.Invalidate();
        UpdateAll();
    }

    private void UpdateAll()
    {
        int count = _shown.Count(v => v.IsChecked);
        _all.CheckState = count == 0 ? CheckState.Unchecked : count == _shown.Count ? CheckState.Checked : CheckState.Indeterminate;
        _all.Enabled = _shown.Count > 0;
    }

    private void Accept()
    {
        // What was typed just before Enter counts.
        if (_typing.Enabled)
        {
            Search();
        }

        string condition = _operator is null ? "" : FilterCondition.Format(Chosen, _operand!.Text, _to!.Text);
        // What was searched for is what is meant: only its checked values stay.
        bool all = _shown.Count == _values.Count && _shown.All(v => v.IsChecked);
        object?[]? values = all ? null : [.. _shown.Where(v => v.IsChecked).Select(v => v.Value)];
        Close();
        _grid.NTSetFilter(Column, condition, values!);
    }

    private bool MenuKey(Keys keyData)
    {
        if (_operator is { DroppedDown: true })
        {
            return false;
        }

        switch (keyData)
        {
            case Keys.Enter when !(_cancel.Focused || _clear.Focused):
                Accept();
                return true;

            case Keys.Escape:
                Close(ToolStripDropDownCloseReason.Keyboard);
                return true;

            case Keys.Tab or (Keys.Shift | Keys.Tab):
                List<Control> stops = [.. _panel.Controls.Cast<Control>().Where(c => c.CanSelect).OrderBy(c => c.TabIndex)];
                int next = stops.FindIndex(c => c.ContainsFocus) + (keyData == Keys.Tab ? 1 : -1);
                stops[(next + stops.Count) % stops.Count].Focus();
                return true;

            case Keys.Down when _search is { Focused: true }:
                _list.Focus();
                return true;

            case Keys.Up when _list.Focused && _list.CurrentCellAddress.Y <= 0 && _search is not null:
                _search.Focus();
                return true;

            default:
                return false;
        }
    }

    private sealed class MenuPanel(DataGridViewFilterMenu menu) : Panel
    {
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => menu.MenuKey(keyData) || base.ProcessCmdKey(ref msg, keyData);
    }

    /// <summary>The values with their check boxes and counts: a virtual grid, for columns with thousands of values.</summary>
    private sealed class ValueList : DataGridView
    {
        private readonly DataGridViewFilterMenu _menu;
        private IReadOnlyList<FilterValue> _lines = [];

        internal ValueList(DataGridViewFilterMenu menu)
        {
            _menu = menu;
            VirtualMode = true;
            ReadOnly = true;
            AllowUserToAddRows = false;
            AllowUserToDeleteRows = false;
            AllowUserToResizeRows = false;
            AllowUserToResizeColumns = false;
            RowHeadersVisible = false;
            ColumnHeadersVisible = false;
            MultiSelect = false;
            StandardTab = true;
            SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            CellBorderStyle = DataGridViewCellBorderStyle.None;
            BorderStyle = BorderStyle.None;
            BackgroundColor = SystemColors.Window;
            ShowCurrentLine(false);
            int text = TextRenderer.MeasureText("Ag", menu._grid.Font).Height;
            RowTemplate.Height = Math.Max(menu.Units(24), text + menu.Units(6));
            Columns.AddRange(
                new DataGridViewCheckBoxColumn { Name = "check", Width = menu.Units(26), HeaderText = Text("AllText") },
                new DataGridViewTextBoxColumn { Name = "text", AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, HeaderText = Text("ValueText") },
                new DataGridViewTextBoxColumn { Name = "count", AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells, HeaderText = "#", DefaultCellStyle = { Alignment = DataGridViewContentAlignment.MiddleRight, Format = "N0" } });
        }

        internal void ShowValues(IReadOnlyList<FilterValue> lines)
        {
            _lines = [];
            RowCount = 0;
            _lines = lines;
            RowCount = lines.Count;
            Invalidate();
        }

        // The arrows and Space need a line to begin with.
        protected override void OnGotFocus(EventArgs e)
        {
            if (CurrentCellAddress.Y < 0 && _lines.Count > 0)
            {
                CurrentCell = this[1, 0];
            }

            ShowCurrentLine(true);
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            ShowCurrentLine(false);
            base.OnLostFocus(e);
        }

        // The check boxes tell what is chosen; the current line matters only to the keyboard.
        private void ShowCurrentLine(bool show)
        {
            DefaultCellStyle.SelectionBackColor = show ? SystemColors.Highlight : SystemColors.Window;
            DefaultCellStyle.SelectionForeColor = show ? SystemColors.HighlightText : SystemColors.WindowText;
        }

        protected override void OnCellValueNeeded(DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < _lines.Count)
            {
                FilterValue line = _lines[e.RowIndex];
                e.Value = e.ColumnIndex switch { 0 => line.IsChecked, 1 => line.Text, _ => line.Count };
            }
        }

        protected override void OnCellClick(DataGridViewCellEventArgs e)
        {
            base.OnCellClick(e);
            Toggle(e.RowIndex);
        }

        protected override void OnCellFormatting(DataGridViewCellFormattingEventArgs e)
        {
            // The counts are less important than the values.
            if (e.ColumnIndex == 2 && e.CellStyle is { } style)
            {
                style.ForeColor = VisualPaint.Mix(NTTheme.Resolve(style.ForeColor), NTTheme.Resolve(style.BackColor), 0.65);
            }

            base.OnCellFormatting(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyData == Keys.Space)
            {
                Toggle(CurrentCellAddress.Y);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }

            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            // The check box cell would click itself: a second time.
            if (e.KeyData != Keys.Space)
            {
                base.OnKeyUp(e);
            }
        }

        private void Toggle(int row)
        {
            if (row >= 0 && row < _lines.Count)
            {
                _lines[row].IsChecked = !_lines[row].IsChecked;
                InvalidateRow(row);
                _menu.UpdateAll();
            }
        }
    }
}
