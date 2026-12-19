// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace ThemeBuilder;

/// <summary>
///  The first page of the editor: the theme's name and base, its accent color (with the shades derived from it), the
///  colors most applications notice, the shapes (corner radii, caption) and the window chrome, the title font and the
///  animations. Everything else is on the other pages.
/// </summary>
internal sealed class QuickEditor : UserControl
{
    private static readonly (string Name, string Text)[] s_keyColors =
    [
        ("Control", "Form and control background"),
        ("ControlText", "Text"),
        ("Window", "Field and list background"),
        ("WindowText", "Field and list text"),
        ("Highlight", "Selection"),
        ("HighlightText", "Selected text"),
        ("GrayText", "Disabled text"),
        ("Button.Face", "Button"),
        ("Button.Text", "Button text"),
        ("Button.Border", "Button border"),
        ("Button.DefaultFace", "Default button"),
        ("Button.DefaultText", "Default button text"),
        ("Edit.Border", "Field border"),
        ("Edit.BorderFocused", "Focused field border"),
        ("Menu", "Menu background"),
        ("MenuText", "Menu text"),
        ("Window.Caption.Back", "Title bar"),
        ("Window.Caption.Text", "Title"),
        ("Window.Border.Active", "Window border"),
        ("Info", "Tooltip"),
        ("InfoText", "Tooltip text"),
    ];

    private static readonly (string Name, string Text, int Max)[] s_shapes =
    [
        ("Window.CornerRadius", "Window corners", 24),
        ("Menu.CornerRadius", "Menu corners", 24),
        ("ToolTip.Radius", "Tooltip corners", 16),
        ("Window.CaptionHeight", "Caption height", 60),
        ("Window.CaptionButtonWidth", "Caption button width", 80),
        ("ScrollBar.Size", "Scroll bar size", 32),
    ];

    private static readonly (string Text, string? Metric)[] s_chromes =
    [
        ("Windows", null),
        ("Classic (3D)", "Window.Classic"),
        ("macOS (traffic lights)", "Window.Mac"),
        ("GNOME (header bar)", "Window.Gnome"),
        ("Material Design 3", "Window.Material"),
    ];

    private readonly ThemeDocument _document;
    private readonly TextBox _name;
    private readonly TextBox _displayName;
    private readonly TextBox _author;
    private readonly TextBox _description;
    private readonly ComboBox _base;
    private readonly ComboBox _mode;
    private readonly SwatchButton _accent;
    private readonly TextBox _accentText;
    private readonly ComboBox _chrome;
    private readonly TextBox _titleFont;
    private readonly CheckBox _animations;
    private readonly ContrastPanel _contrast;
    private readonly List<SwatchButton> _accentPresets = [];
    private readonly List<(string Name, SwatchButton Swatch, TextBox Text)> _colorRows = [];
    private readonly List<(string Name, NumericUpDown Box)> _shapeRows = [];
    private readonly Dictionary<string, Label> _colorLabels = [];
    private Font? _bold;
    private bool _loading;

    internal QuickEditor(ThemeDocument document)
    {
        _document = document;
        AutoScroll = true;
        FlowLayoutPanel page = new()
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 6, 10, 10),
            Location = Point.Empty,
        };

        // Theme
        TableLayoutPanel theme = Table();
        _name = new TextBox { Width = 220 };
        Commit(_name, () => _document.Name = _name.Text);
        _displayName = new TextBox { Width = 220 };
        Commit(_displayName, () => _document.Set(ThemeSection.Info, "DisplayName", _displayName.Text));
        _author = new TextBox { Width = 220 };
        Commit(_author, () => _document.Set(ThemeSection.Info, "Author", _author.Text));
        _description = new TextBox { Width = 220 };
        Commit(_description, () => _document.Set(ThemeSection.Info, "Description", _description.Text));
        _base = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        _base.Items.AddRange([.. Application.BuiltInThemes]);
        _base.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && _base.SelectedItem is string name)
            {
                _document.BaseName = name;
            }
        };
        _mode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        _mode.Items.AddRange(["As the base theme", "Light", "Dark"]);
        _mode.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading)
            {
                _document.DarkOverride = _mode.SelectedIndex switch { 1 => false, 2 => true, _ => null };
            }
        };
        AddRow(theme, "File name", _name);
        AddRow(theme, "Display name", _displayName);
        AddRow(theme, "Author", _author);
        AddRow(theme, "Description", _description);
        AddRow(theme, "Based on", _base);
        AddRow(theme, "Color mode", _mode);
        page.Controls.Add(Header("Theme", top: 0));
        page.Controls.Add(theme);

        // Accent
        page.Controls.Add(Header("Accent"));
        _accent = new SwatchButton();
        _accent.Click += (_, _) =>
        {
            if (Pickers.PickColor(this, _accent.Color) is { } color)
            {
                ApplyAccent(color);
            }
        };
        _accentText = new TextBox { Width = 90 };
        Commit(_accentText, () =>
        {
            if (_document.ResolveColor(_accentText.Text) is { } color)
            {
                ApplyAccent(color);
            }
        });
        FlowLayoutPanel accentRow = Row(_accent, _accentText);
        foreach (Color preset in new[] { "#0078D4", "#2563EB", "#7C3AED", "#DB2777", "#DC2626", "#EA580C", "#16A34A", "#0D9488", "#18181B" }.Select(ColorTranslator.FromHtml))
        {
            SwatchButton chip = new() { Color = preset, Size = new Size(26, 23), Margin = new Padding(0, 2, 2, 2) };
            chip.Click += (_, _) => ApplyAccent(preset);
            _accentPresets.Add(chip);
            accentRow.Controls.Add(chip);
        }

        page.Controls.Add(accentRow);
        page.Controls.Add(Note("Sets Accent and its shades (AccentDark, AccentLight, AccentHover), the selection colors and, where the base theme has them, the default button and the checked check box."));

        // Contrast
        page.Controls.Add(Header("Contrast"));
        _contrast = new ContrastPanel(_document);
        page.Controls.Add(_contrast);
        page.Controls.Add(Note("WCAG 2 contrast ratios of the text colors on their backgrounds: AA needs 4.5 : 1 (3 : 1 for large text), AAA 7 : 1."));

        // Key colors
        page.Controls.Add(Header("Colors"));
        TableLayoutPanel colors = Table();
        foreach ((string name, string text) in s_keyColors)
        {
            SwatchButton swatch = new();
            TextBox value = new() { Width = 130 };
            string key = name;
            swatch.Click += (_, _) =>
            {
                if (Pickers.PickColor(this, swatch.Color) is { } color)
                {
                    _document.Set(ThemeSection.Palette, key, ThemeDocument.ToHex(color));
                }
            };
            Commit(value, () =>
            {
                if (value.Text.Length == 0 || _document.ResolveColor(value.Text) is not null)
                {
                    _document.Set(ThemeSection.Palette, key, value.Text);
                }
                else
                {
                    value.Text = _document.Get(ThemeSection.Palette, key) ?? string.Empty;
                }
            });
            Label label = new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 12, 0) };
            new ToolTip().SetToolTip(label, name);
            colors.Controls.Add(label);
            _colorLabels[name] = label;
            colors.Controls.Add(Row(swatch, value));
            _colorRows.Add((name, swatch, value));
        }

        page.Controls.Add(colors);
        LinkLabel allColors = new() { Text = "All the colors of the palette...", AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        allColors.LinkClicked += (_, _) => ShowAllColors?.Invoke(this, EventArgs.Empty);
        page.Controls.Add(allColors);

        // Shapes and chrome
        page.Controls.Add(Header("Shapes"));
        TableLayoutPanel shapes = Table();
        foreach ((string name, string text, int max) in s_shapes)
        {
            NumericUpDown box = new() { Minimum = 0, Maximum = max, Width = 70 };
            string key = name;
            box.ValueChanged += (_, _) =>
            {
                if (!_loading)
                {
                    _document.Set(ThemeSection.Metrics, key, ((int)box.Value).ToString(CultureInfo.InvariantCulture));
                }
            };
            AddRow(shapes, text, box);
            _shapeRows.Add((name, box));
        }

        _chrome = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
        _chrome.Items.AddRange(s_chromes.Select(c => (object)c.Text).ToArray());
        _chrome.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading)
            {
                _document.SetMany(ThemeSection.Metrics, s_chromes.Where(c => c.Metric is not null).Select((c, i) =>
                    new KeyValuePair<string, string?>(c.Metric!, s_chromes[_chrome.SelectedIndex].Metric == c.Metric ? "1" : "0")));
            }
        };
        AddRow(shapes, "Window chrome", _chrome);
        _titleFont = new TextBox { Width = 160 };
        Commit(_titleFont, () => _document.Set(ThemeSection.Fonts, "Window.Title", _titleFont.Text));
        Button pickFont = new() { Text = "...", Width = 30, Height = 23, Margin = new Padding(0, 2, 0, 2) };
        pickFont.Click += (_, _) =>
        {
            if (Pickers.PickFont(this, _titleFont.Text) is { } font)
            {
                _document.Set(ThemeSection.Fonts, "Window.Title", font);
            }
        };
        AddRow(shapes, "Title font", Row(_titleFont, pickFont));
        _animations = new CheckBox { Text = "Window, menu and tooltip animations", AutoSize = true };
        _animations.CheckedChanged += (_, _) =>
        {
            if (!_loading)
            {
                _document.SetMany(ThemeSection.Animations, Catalog.KnownAnimations.Keys.Select(k =>
                    new KeyValuePair<string, string?>(k, _animations.Checked ? null : "none")));
            }
        };
        page.Controls.Add(shapes);
        page.Controls.Add(_animations);

        Controls.Add(page);
        LoadValues();
    }

    /// <summary>The accent color presets, for the self-test.</summary>
    internal IReadOnlyList<SwatchButton> AccentPresets => _accentPresets;

    internal ContrastPanel Contrast => _contrast;

    internal TextBox NameBox => _name;

    internal TextBox AuthorBox => _author;

    /// <summary>Occurs when the user asks for the whole palette.</summary>
    internal event EventHandler? ShowAllColors;

    internal void OnDocumentChanged(ThemeSection? section) => LoadValues();

    private void LoadValues()
    {
        _loading = true;
        try
        {
            SetText(_name, _document.Name);
            // The information of the base theme ("Aero", its author...) is not this theme's: only shown as a hint.
            SetInfo(_displayName, "DisplayName");
            SetInfo(_author, "Author");
            SetInfo(_description, "Description");
            _base.SelectedItem = Application.BuiltInThemes.FirstOrDefault(t => t.Equals(_document.BaseName, StringComparison.OrdinalIgnoreCase));
            _mode.SelectedIndex = _document.DarkOverride switch { false => 1, true => 2, _ => 0 };
            _accent.Color = _document.PaletteColor("Accent") ?? Color.Empty;
            SetText(_accentText, _document.Get(ThemeSection.Palette, "Accent") ?? string.Empty);
            foreach ((string name, SwatchButton swatch, TextBox text) in _colorRows)
            {
                // Colors the base theme does not have (the default button of windows11...) are hidden.
                bool available = _document.Base.Palette.ContainsKey(name) || _document.IsOverridden(ThemeSection.Palette, name);
                swatch.Parent!.Visible = available;
                _colorLabels[name].Visible = available;
                swatch.Color = _document.PaletteColor(name) ?? Color.Transparent;
                SetText(text, _document.Get(ThemeSection.Palette, name) ?? string.Empty);
                text.Font = _document.IsOverridden(ThemeSection.Palette, name) ? _bold ??= new Font(Font, FontStyle.Bold) : Font;
            }

            foreach ((string name, NumericUpDown box) in _shapeRows)
            {
                int value = int.TryParse(_document.Get(ThemeSection.Metrics, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : Default(name);
                box.Value = Math.Clamp(value, (int)box.Minimum, (int)box.Maximum);
            }

            _contrast.Recompute();
            int chrome = Array.FindIndex(s_chromes, c => c.Metric is not null && _document.Get(ThemeSection.Metrics, c.Metric) == "1");
            _chrome.SelectedIndex = Math.Max(0, chrome);
            SetText(_titleFont, _document.Get(ThemeSection.Fonts, "Window.Title") ?? "Segoe UI, 9pt");
            _animations.Checked = Catalog.KnownAnimations.Keys.Any(k => _document.Get(ThemeSection.Animations, k) is { } a && a != "none");
        }
        finally
        {
            _loading = false;
        }
    }

    /// <summary>The defaults in code of the shapes a base theme may not list (docs/THEMES.md).</summary>
    private static int Default(string metric) => metric switch
    {
        "Window.CaptionHeight" => 30,
        "Window.CaptionButtonWidth" => 46,
        "ScrollBar.Size" => 17,
        _ => 0,
    };

    /// <summary>The accent and the colors derived from it, mixed toward the theme's field color (dark themes: toward the dark surface).</summary>
    private void ApplyAccent(Color accent)
    {
        accent = Color.FromArgb(255, accent);
        Color surface = _document.PaletteColor("Window") ?? (_document.IsDark ? Color.FromArgb(32, 32, 32) : Color.White);
        bool dark = _document.IsDark;
        string onAccent = Luminance(accent) > 0.55 ? "#000000" : "#FFFFFF";
        Dictionary<string, string?> values = new()
        {
            ["Accent"] = ThemeDocument.ToHex(accent),
            ["AccentDark"] = ThemeDocument.ToHex(dark ? Mix(accent, Color.White, 0.4) : Mix(accent, Color.Black, 0.3)),
            ["AccentLight"] = ThemeDocument.ToHex(Mix(accent, surface, dark ? 0.7 : 0.8)),
            ["AccentHover"] = ThemeDocument.ToHex(Mix(accent, surface, dark ? 0.82 : 0.9)),
            ["Highlight"] = "@Accent",
            ["HighlightText"] = onAccent,
            ["HotTrack"] = "@Accent",
            ["MenuHighlight"] = "@Accent",
        };
        foreach (string name in new[] { "Button.DefaultFace", "Button.DefaultBorder", "Check.CheckedFill", "Check.CheckedBorder", "Switch.OnFill" })
        {
            if (_document.Base.Palette.ContainsKey(name))
            {
                values[name] = "@Accent";
            }
        }

        if (_document.Base.Palette.ContainsKey("Button.DefaultText"))
        {
            values["Button.DefaultText"] = onAccent;
        }

        if (_document.Base.Palette.ContainsKey("Button.DefaultHotFace"))
        {
            values["Button.DefaultHotFace"] = "@AccentDark";
        }

        _document.SetMany(ThemeSection.Palette, values);
    }

    private static Color Mix(Color a, Color b, double amount)
        => Color.FromArgb(
            (int)Math.Round(a.R + ((b.R - a.R) * amount)),
            (int)Math.Round(a.G + ((b.G - a.G) * amount)),
            (int)Math.Round(a.B + ((b.B - a.B) * amount)));

    private static double Luminance(Color c) => ((0.2126 * c.R) + (0.7152 * c.G) + (0.0722 * c.B)) / 255;

    private void SetInfo(TextBox box, string key)
    {
        SetText(box, _document.Overrides(ThemeSection.Info).TryGetValue(key, out string? value) ? value : string.Empty);
        box.PlaceholderText = _document.Base.Info.TryGetValue(key, out BaseValue b) ? b.Value : string.Empty;
    }

    /// <summary>Shows a value of the document, unless the user is typing another one in the box.</summary>
    private static void SetText(TextBox box, string text)
    {
        if (box.Modified && box.Focused)
        {
            return;
        }

        if (box.Text != text)
        {
            box.Text = text;
        }

        box.Modified = false;
    }

    /// <summary>Applies what the user typed in a text box on Enter and when it loses the focus (not a value shown by <see cref="LoadValues"/>).</summary>
    private void Commit(TextBox box, Action apply)
    {
        void Apply()
        {
            if (!_loading && box.Modified)
            {
                box.Modified = false;
                apply();
            }
        }

        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                Apply();
                e.SuppressKeyPress = true;
            }
        };
        box.Leave += (_, _) => Apply();
    }

    private static TableLayoutPanel Table()
    {
        TableLayoutPanel table = new() { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0) };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        return table;
    }

    private static void AddRow(TableLayoutPanel table, string text, Control control)
    {
        table.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 12, 0) });
        control.Margin = new Padding(0, 2, 0, 2);
        table.Controls.Add(control);
    }

    private static FlowLayoutPanel Row(params Control[] controls)
    {
        FlowLayoutPanel row = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0) };
        row.Controls.AddRange(controls);
        return row;
    }

    private Label Header(string text, int top = 16) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font(Font.FontFamily, Font.Size + 3f),
        Margin = new Padding(0, top, 0, 6),
    };

    private static Label Note(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(390, 0),
        ForeColor = SystemColors.GrayText,
        Margin = new Padding(0, 2, 0, 0),
    };
}
