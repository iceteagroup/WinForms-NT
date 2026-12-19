// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace ThemeBuilder;

/// <summary>
///  The values of one section of the theme (palette, metrics, fonts, animations or information) in a grid: a swatch
///  (colors), the name, the value in use (editable) and the base theme's value. Overridden values are bold; an empty
///  value or the base value removes the override. A filter, a group list and "Overridden only" narrow the list.
/// </summary>
internal sealed class EntryGrid : UserControl
{
    private const int SwatchColumn = 0;
    private const int NameColumn = 1;
    private const int ValueColumn = 2;
    private const int BaseColumn = 3;

    private readonly ThemeDocument _document;
    private readonly ThemeSection _section;
    private readonly DataGridView _grid;
    private readonly TextBox _filter;
    private readonly ComboBox _group;
    private readonly CheckBox _overriddenOnly;
    private readonly Button _pick;
    private readonly Button _reset;
    private readonly Label _hint;
    private readonly ToolTip _toolTip = new();
    private Font? _boldFont;
    private bool _populating;

    internal EntryGrid(ThemeDocument document, ThemeSection section)
    {
        _document = document;
        _section = section;

        _filter = new TextBox { PlaceholderText = "Filter by name or value", Width = 170, Margin = new Padding(0, 3, 6, 3) };
        _filter.TextChanged += (_, _) => Populate();
        _group = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, Margin = new Padding(0, 3, 6, 3) };
        _group.SelectedIndexChanged += (_, _) => Populate();
        _overriddenOnly = new CheckBox { Text = "Overridden only", AutoSize = true, Margin = new Padding(0, 6, 0, 3) };
        _overriddenOnly.CheckedChanged += (_, _) => Populate();
        FlowLayoutPanel top = new() { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(6, 6, 6, 0) };
        top.Controls.AddRange([_filter, _group, _overriddenOnly]);

        _pick = new Button { Text = section switch { ThemeSection.Palette => "Pick color...", ThemeSection.Fonts => "Pick font...", _ => "Edit..." }, AutoSize = true };
        _pick.Click += (_, _) => PickValue();
        _reset = new Button { Text = "Reset to base", AutoSize = true };
        _reset.Click += (_, _) => ResetSelected();
        Button add = new() { Text = "Add...", AutoSize = true };
        add.Click += (_, _) => AddEntry();
        _hint = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(8, 8, 0, 0), MaximumSize = new Size(440, 0) };
        FlowLayoutPanel bottom = new() { Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true, Padding = new Padding(6, 3, 6, 6) };
        bottom.Controls.AddRange([_pick, _reset, add, _hint]);

        _grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
            BackgroundColor = SystemColors.Window,
            BorderStyle = BorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 26,
        };
        _grid.RowTemplate.Height = 24;
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "", ReadOnly = true, Width = 30, AutoSizeMode = DataGridViewAutoSizeColumnMode.None, Visible = section == ThemeSection.Palette, Resizable = DataGridViewTriState.False });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Name", ReadOnly = true, FillWeight = 42 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Value", FillWeight = 34 });
        _grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Base value", ReadOnly = true, FillWeight = 24 });
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
        }

        _grid.Columns[BaseColumn].DefaultCellStyle.ForeColor = SystemColors.GrayText;
        _grid.CellPainting += OnCellPainting;
        _grid.CellValidating += OnCellValidating;
        _grid.CellEndEdit += OnCellEndEdit;
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && (e.ColumnIndex == SwatchColumn || (_section == ThemeSection.Fonts && e.ColumnIndex != ValueColumn)))
            {
                PickValue();
            }
        };
        _grid.SelectionChanged += (_, _) => UpdateButtons();
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && !_grid.IsCurrentCellInEditMode)
            {
                ResetSelected();
                e.Handled = true;
            }
        };
        _grid.EditingControlShowing += OnEditingControlShowing;

        Controls.Add(_grid);
        Controls.Add(top);
        Controls.Add(bottom);
        RefreshGroups();
        Populate();
    }

    /// <summary>The grid, for the self-test.</summary>
    internal DataGridView Grid => _grid;

    /// <summary>Shows the row of <paramref name="name"/> (clears the filters if needed).</summary>
    internal void Reveal(string name)
    {
        if (FindRow(name) is null)
        {
            _filter.Text = string.Empty;
            _overriddenOnly.Checked = false;
            _group.SelectedIndex = 0;
        }

        if (FindRow(name) is { } row)
        {
            _grid.ClearSelection();
            row.Selected = true;
            _grid.CurrentCell = row.Cells[NameColumn];
            _grid.FirstDisplayedScrollingRowIndex = Math.Max(0, row.Index - 3);
        }
    }

    /// <summary>The document changed: refresh the values (and the groups when the base theme may have changed).</summary>
    internal void OnDocumentChanged(ThemeSection? section)
    {
        if (_grid.IsCurrentCellInEditMode)
        {
            return;
        }

        if (section is null)
        {
            RefreshGroups();
        }

        Populate();
    }

    private IEnumerable<string> AllKeys()
        => _document.Keys(_section).Concat(Catalog.Extra(_section)).Distinct(StringComparer.OrdinalIgnoreCase);

    private void RefreshGroups()
    {
        string? selected = _group.SelectedItem as string;
        _group.BeginUpdate();
        _group.Items.Clear();
        _group.Items.Add("All groups");
        foreach (string group in AllKeys().Select(k => Catalog.Group(_section, k)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
        {
            _group.Items.Add(group);
        }

        _group.EndUpdate();
        int index = selected is null ? 0 : _group.Items.IndexOf(selected);
        _group.SelectedIndex = index < 0 ? 0 : index;
    }

    private void Populate()
    {
        if (_populating)
        {
            return;
        }

        _populating = true;
        try
        {
            string? current = _grid.CurrentRow?.Cells[NameColumn].Value as string;
            int first = _grid.FirstDisplayedScrollingRowIndex;
            string filter = _filter.Text.Trim();
            string? group = _group.SelectedIndex > 0 ? _group.SelectedItem as string : null;
            BaseTheme theme = _document.Base;

            List<string> keys = [];
            foreach (string key in AllKeys())
            {
                string? value = _document.Get(_section, key);
                if (_overriddenOnly.Checked && !_document.IsOverridden(_section, key))
                {
                    continue;
                }

                if (group is not null && !string.Equals(Catalog.Group(_section, key), group, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (filter.Length > 0 && !key.Contains(filter, StringComparison.OrdinalIgnoreCase)
                    && value?.Contains(filter, StringComparison.OrdinalIgnoreCase) != true)
                {
                    continue;
                }

                keys.Add(key);
            }

            _grid.SuspendLayout();
            _grid.Rows.Clear();
            _boldFont ??= new Font(_grid.Font, FontStyle.Bold);
            foreach (string key in keys)
            {
                string baseText = theme[_section].TryGetValue(key, out BaseValue b) ? b.Value : "(default)";
                int index = _grid.Rows.Add(string.Empty, key, _document.Get(_section, key) ?? string.Empty, baseText);
                DataGridViewRow row = _grid.Rows[index];
                row.Tag = key;
                string description = Catalog.Describe(_section, key);
                row.Cells[NameColumn].ToolTipText = description.Length > 0 ? description : b.Origin is { Length: > 0 } origin ? $"Defined by {origin}" : string.Empty;
                if (_document.IsOverridden(_section, key))
                {
                    row.Cells[NameColumn].Style.Font = _boldFont;
                    row.Cells[ValueColumn].Style.Font = _boldFont;
                }
            }

            _grid.ResumeLayout();
            if (current is not null && FindRow(current) is { } again)
            {
                _grid.CurrentCell = again.Cells[NameColumn];
            }

            if (first >= 0 && first < _grid.Rows.Count)
            {
                _grid.FirstDisplayedScrollingRowIndex = first;
            }

        }
        finally
        {
            _populating = false;
        }

        UpdateButtons();
    }

    private DataGridViewRow? FindRow(string name)
        => _grid.Rows.Cast<DataGridViewRow>().FirstOrDefault(r => string.Equals(r.Tag as string, name, StringComparison.OrdinalIgnoreCase));

    private IEnumerable<string> SelectedKeys()
        => _grid.SelectedRows.Cast<DataGridViewRow>().Select(r => r.Tag as string).OfType<string>()
            .DefaultIfEmpty(_grid.CurrentRow?.Tag as string).OfType<string>();

    private void UpdateButtons()
    {
        _reset.Enabled = SelectedKeys().Any(k => _document.IsOverridden(_section, k));
        _pick.Enabled = _grid.CurrentRow is not null;
        int overridden = _document.Overrides(_section).Count;
        string counts = $"{_grid.Rows.Count} shown, {overridden} overridden";
        if (_section == ThemeSection.Palette && _grid.CurrentRow?.Tag is string key)
        {
            // What a color change affects: the colors and the parts that reference it.
            string[] users = _document.UsedBy(ThemeSection.Palette, key).ToArray();
            _hint.Text = users.Length == 0
                ? $"{counts}. {key} is not referenced."
                : $"{counts}. {key} is used by {string.Join(", ", users.Take(4))}{(users.Length > 4 ? $" and {users.Length - 4} more" : string.Empty)}.";
            _toolTip.SetToolTip(_hint, users.Length == 0 ? null : string.Join(Environment.NewLine, users));
        }
        else
        {
            _hint.Text = counts;
        }
    }

    private void OnCellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex != SwatchColumn || e.RowIndex < 0 || e.Graphics is null)
        {
            return;
        }

        e.PaintBackground(e.CellBounds, true);
        if (_grid.Rows[e.RowIndex].Tag is string key && _document.PaletteColor(key) is { } color)
        {
            Rectangle swatch = new(e.CellBounds.X + 6, e.CellBounds.Y + 4, e.CellBounds.Width - 12, e.CellBounds.Height - 9);
            Swatches.Paint(e.Graphics, swatch, color);
        }

        e.Handled = true;
    }

    private void OnCellValidating(object? sender, DataGridViewCellValidatingEventArgs e)
    {
        if (e.ColumnIndex != ValueColumn || _grid.Rows[e.RowIndex].Tag is not string)
        {
            return;
        }

        string text = e.FormattedValue as string ?? string.Empty;
        string? error = Validate(text);
        _grid.Rows[e.RowIndex].ErrorText = error ?? string.Empty;
        if (error is not null)
        {
            e.Cancel = true;
        }
    }

    private string? Validate(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return _section switch
        {
            ThemeSection.Metrics when !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out _) => "A metric is a whole number.",
            ThemeSection.Palette when _document.ResolveColor(text) is null => "Not a color: #RRGGBB, #AARRGGBB, @Name, a color name, optionally /NN% (opacity).",
            _ => null,
        };
    }

    private void OnCellEndEdit(object? sender, DataGridViewCellEventArgs e)
    {
        if (e.ColumnIndex != ValueColumn || e.RowIndex < 0 || _grid.Rows[e.RowIndex].Tag is not string key)
        {
            return;
        }

        string text = _grid.Rows[e.RowIndex].Cells[ValueColumn].Value as string ?? string.Empty;
        _grid.Rows[e.RowIndex].ErrorText = string.Empty;
        _document.Set(_section, key, text);
    }

    private void OnEditingControlShowing(object? sender, DataGridViewEditingControlShowingEventArgs e)
    {
        if (e.Control is not TextBox box)
        {
            return;
        }

        // References to other palette colors (or animation presets) are completed while typing.
        AutoCompleteStringCollection source = [];
        if (_section == ThemeSection.Palette)
        {
            source.AddRange(_document.Keys(ThemeSection.Palette).Select(k => "@" + k).ToArray());
        }
        else if (_section == ThemeSection.Animations)
        {
            source.AddRange(Catalog.AnimationPresets);
        }

        box.AutoCompleteCustomSource = source;
        box.AutoCompleteSource = AutoCompleteSource.CustomSource;
        box.AutoCompleteMode = source.Count > 0 ? AutoCompleteMode.SuggestAppend : AutoCompleteMode.None;
    }

    private void PickValue()
    {
        if (_grid.CurrentRow?.Tag is not string key)
        {
            return;
        }

        string current = _document.Get(_section, key) ?? string.Empty;
        string? value = _section switch
        {
            ThemeSection.Palette => Pickers.PickColor(this, _document.ResolveColor(current) ?? Color.White) is { } color ? ThemeDocument.ToHex(color) : null,
            ThemeSection.Fonts => Pickers.PickFont(this, current),
            _ => Pickers.EditText(this, key, current, _section == ThemeSection.Animations ? Catalog.AnimationPresets : null),
        };

        if (value is not null && Validate(value) is null)
        {
            _document.Set(_section, key, value);
        }
    }

    private void ResetSelected()
    {
        List<string> keys = SelectedKeys().Where(k => _document.IsOverridden(_section, k)).ToList();
        if (keys.Count > 0)
        {
            _document.SetMany(_section, keys.Select(k => new KeyValuePair<string, string?>(k, null)));
        }
    }

    private void AddEntry()
    {
        string? name = Pickers.EditText(this, "New name", _section switch
        {
            ThemeSection.Palette => "MyApp.Brand",
            ThemeSection.Metrics => "Window.CornerRadius",
            _ => string.Empty,
        }, null, "Name of the new entry");
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        name = name.Trim();
        string initial = _document.Get(_section, name) ?? _section switch
        {
            ThemeSection.Palette => "#3366CC",
            ThemeSection.Metrics => "0",
            ThemeSection.Fonts => "Segoe UI, 9pt",
            ThemeSection.Animations => "none",
            _ => "",
        };
        if (!_document.IsOverridden(_section, name))
        {
            _document.Set(_section, name, initial);
        }

        BeginInvoke(() => Reveal(name));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _boldFont?.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
