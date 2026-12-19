// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace ThemeBuilder;

/// <summary>
///  The visual style parts of the theme ("CLASS/part/state": style, docs/THEMES.md): the list of the base theme's keys,
///  the base style and the style of this theme as JSON. A key of the theme replaces the base style of that key.
/// </summary>
internal sealed class PartsEditor : UserControl
{
    private static readonly JsonSerializerOptionsHolder s_indent = new();

    private readonly ThemeDocument _document;
    private readonly TextBox _filter;
    private readonly ListBox _keys;
    private readonly TextBox _baseText;
    private readonly TextBox _overrideText;
    private readonly Label _status;
    private readonly Button _apply;
    private readonly Button _reset;
    private bool _loading;

    internal PartsEditor(ThemeDocument document)
    {
        _document = document;
        Font mono = new(FontFamily.GenericMonospace, 9f);

        _filter = new TextBox { Dock = DockStyle.Top, PlaceholderText = "Filter (BUTTON, EDIT/1, TAB...)" };
        _filter.TextChanged += (_, _) => PopulateKeys();
        _keys = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 20 };
        _keys.DrawItem += OnDrawKey;
        _keys.SelectedIndexChanged += (_, _) => ShowSelected();
        Button add = new() { Text = "Add key...", Dock = DockStyle.Bottom, AutoSize = true };
        add.Click += (_, _) => AddKey();
        Panel left = new() { Dock = DockStyle.Fill, Padding = new Padding(6) };
        left.Controls.AddRange([_keys, _filter, add]);

        Label baseLabel = new() { Text = "Base style (read only)", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 2) };
        _baseText = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = mono };
        Panel basePanel = new() { Dock = DockStyle.Fill };
        basePanel.Controls.AddRange([_baseText, baseLabel]);

        Label overrideLabel = new() { Text = "This theme (JSON object; empty: use the base)", Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 6, 0, 2) };
        _overrideText = new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = mono, AcceptsTab = true };
        _overrideText.TextChanged += (_, _) =>
        {
            if (!_loading)
            {
                Check();
            }
        };
        _apply = new Button { Text = "Apply", AutoSize = true };
        _apply.Click += (_, _) => ApplySelected();
        Button copy = new() { Text = "Copy base", AutoSize = true };
        copy.Click += (_, _) =>
        {
            int comment = _baseText.Text.LastIndexOf("// from", StringComparison.Ordinal);
            _overrideText.Text = comment > 0 ? _baseText.Text[..comment].TrimEnd() : string.Empty;
        };
        _reset = new Button { Text = "Reset to base", AutoSize = true };
        _reset.Click += (_, _) =>
        {
            if (_keys.SelectedItem is string key)
            {
                _document.Set(ThemeSection.Parts, key, null);
            }
        };
        _status = new Label { AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
        FlowLayoutPanel buttons = new() { Dock = DockStyle.Bottom, AutoSize = true, Padding = new Padding(0, 4, 0, 0) };
        buttons.Controls.AddRange([_apply, copy, _reset, _status]);
        Panel overridePanel = new() { Dock = DockStyle.Fill };
        overridePanel.Controls.AddRange([_overrideText, overrideLabel, buttons]);

        SplitContainer texts = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Padding = new Padding(0, 0, 6, 6) };
        texts.Panel1.Controls.Add(basePanel);
        texts.Panel2.Controls.Add(overridePanel);

        Label help = new()
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 58,
            Padding = new Padding(6, 6, 6, 0),
            ForeColor = SystemColors.GrayText,
            Text = "Keys are CLASS, CLASS/part or CLASS/part/state (uxtheme names and numbers, * = any). "
                + "Values: fill, border, borderWidth, radius, glyph, text, padding, shape, inset, layers... Colors should reference the palette (@Name).",
        };

        SplitContainer split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
        split.Panel1.Controls.Add(left);
        split.Panel2.Controls.Add(texts);
        Controls.Add(split);
        Controls.Add(help);
        HandleCreated += (_, _) => BeginInvoke(() =>
        {
            split.SplitterDistance = Math.Min(200, split.Width / 2);
            texts.SplitterDistance = Math.Max(80, texts.Height / 2 - 20);
        });
        PopulateKeys();
    }

    internal void OnDocumentChanged(ThemeSection? section)
    {
        if (section is null or ThemeSection.Parts)
        {
            PopulateKeys();
        }
    }

    private void PopulateKeys()
    {
        string? selected = _keys.SelectedItem as string;
        string filter = _filter.Text.Trim();
        _keys.BeginUpdate();
        _keys.Items.Clear();
        foreach (string key in _document.Keys(ThemeSection.Parts))
        {
            if (filter.Length == 0 || key.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                _keys.Items.Add(key);
            }
        }

        _keys.EndUpdate();
        int index = selected is null ? -1 : _keys.Items.IndexOf(selected);
        _keys.SelectedIndex = index >= 0 ? index : _keys.Items.Count > 0 ? 0 : -1;
        ShowSelected();
    }

    private void OnDrawKey(object? sender, DrawItemEventArgs e)
    {
        e.DrawBackground();
        if (e.Index < 0 || _keys.Items[e.Index] is not string key)
        {
            return;
        }

        bool overridden = _document.IsOverridden(ThemeSection.Parts, key);
        using Font font = new(e.Font ?? Font, overridden ? FontStyle.Bold : FontStyle.Regular);
        Color color = (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : SystemColors.WindowText;
        TextRenderer.DrawText(e.Graphics, key, font, Rectangle.Inflate(e.Bounds, -4, 0), color, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    private void ShowSelected()
    {
        _loading = true;
        try
        {
            if (_keys.SelectedItem is not string key)
            {
                _baseText.Text = _overrideText.Text = string.Empty;
                _apply.Enabled = _reset.Enabled = false;
                return;
            }

            _baseText.Text = _document.Base.Parts.TryGetValue(key, out BaseValue b) ? Indent(b.Value) + Environment.NewLine + $"// from {b.Origin}" : "(not in the base theme)";
            _overrideText.Text = _document.Overrides(ThemeSection.Parts).TryGetValue(key, out string? value) ? Indent(value) : string.Empty;
            _reset.Enabled = _document.IsOverridden(ThemeSection.Parts, key);
            Check();
        }
        finally
        {
            _loading = false;
        }
    }

    private bool Check()
    {
        string text = _overrideText.Text.Trim();
        if (text.Length == 0)
        {
            _status.Text = "Uses the base style.";
            _status.ForeColor = SystemColors.GrayText;
            _apply.Enabled = _keys.SelectedItem is string k && _document.IsOverridden(ThemeSection.Parts, k);
            return true;
        }

        try
        {
            JsonNode? node = JsonNode.Parse(text, documentOptions: BaseTheme.JsonOptions);
            bool ok = node is JsonObject;
            _status.Text = ok ? "Valid." : "A style is a JSON object { ... }.";
            _status.ForeColor = ok ? SystemColors.GrayText : Color.Firebrick;
            _apply.Enabled = ok;
            return ok;
        }
        catch (JsonException ex)
        {
            _status.Text = ex.Message.Split('.')[0];
            _status.ForeColor = Color.Firebrick;
            _apply.Enabled = false;
            return false;
        }
    }

    private void ApplySelected()
    {
        if (_keys.SelectedItem is string key && Check())
        {
            string text = _overrideText.Text.Trim();
            _document.Set(ThemeSection.Parts, key, text.Length == 0 ? null : ThemeDocument.Compact(text));
        }
    }

    private void AddKey()
    {
        string? key = Pickers.EditText(this, "Add part", "BUTTON/1/2", null, "Key (CLASS/part/state)");
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        key = key.Trim();
        bool inBase = _document.Base.Parts.ContainsKey(key);
        if (!inBase && !_document.IsOverridden(ThemeSection.Parts, key))
        {
            _document.Set(ThemeSection.Parts, key, "{}");
        }

        _filter.Text = string.Empty;
        BeginInvoke(() =>
        {
            PopulateKeys();
            _keys.SelectedItem = _keys.Items.Cast<string>().FirstOrDefault(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (inBase && !_document.IsOverridden(ThemeSection.Parts, key))
            {
                // Start from the base style; Apply makes it this theme's.
                _overrideText.Text = _baseText.Text[.._baseText.Text.LastIndexOf("//", StringComparison.Ordinal)].TrimEnd();
            }
        });
    }

    private static string Indent(string json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: BaseTheme.JsonOptions)?.ToJsonString(s_indent.Options).ReplaceLineEndings() ?? "null";
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private sealed class JsonSerializerOptionsHolder
    {
        internal JsonSerializerOptions Options { get; } = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    }
}
