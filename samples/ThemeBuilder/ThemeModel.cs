// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ThemeBuilder;

/// <summary>The sections of a theme the builder edits (docs/THEMES.md, Model).</summary>
internal enum ThemeSection
{
    Palette,
    Metrics,
    Fonts,
    Animations,
    Parts,
    Images,
    Info,
}

/// <summary>A value of a base theme, with the theme of the chain that defines it.</summary>
internal readonly record struct BaseValue(string Value, string Origin);

/// <summary>
///  A built-in theme with its base chain flattened: every palette color, metric, font, animation, part and information
///  value it has, in the order of the files (the base first), each with the theme that defines it.
/// </summary>
internal sealed class BaseTheme
{
    private static readonly Dictionary<string, BaseTheme> s_cache = new(StringComparer.OrdinalIgnoreCase);

    internal static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private BaseTheme(string name) => Name = name;

    internal string Name { get; }

    internal bool Dark { get; private set; }

    internal string DisplayName => Info.TryGetValue("DisplayName", out BaseValue v) && v.Value.Length > 0 ? v.Value : Name;

    internal OrderedDictionary<string, BaseValue> Palette { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Metrics { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Fonts { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Animations { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Parts { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Images { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> Info { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal OrderedDictionary<string, BaseValue> this[ThemeSection section] => section switch
    {
        ThemeSection.Palette => Palette,
        ThemeSection.Metrics => Metrics,
        ThemeSection.Fonts => Fonts,
        ThemeSection.Animations => Animations,
        ThemeSection.Parts => Parts,
        ThemeSection.Images => Images,
        _ => Info,
    };

    /// <summary>The built-in theme <paramref name="name"/> (<see cref="Application.BuiltInThemes"/>), flattened.</summary>
    /// <exception cref="ArgumentException">There is no such built-in theme.</exception>
    internal static BaseTheme Get(string name)
    {
        lock (s_cache)
        {
            if (s_cache.TryGetValue(name, out BaseTheme? cached))
            {
                return cached;
            }
        }

        using Stream stream = typeof(Form).Assembly.GetManifestResourceStream($"System.Windows.Forms.Themes.{name.ToLowerInvariant()}.json")
            ?? throw new ArgumentException($"'{name}' is not a built-in theme.", nameof(name));
        using JsonDocument document = JsonDocument.Parse(stream, JsonOptions);
        JsonElement root = document.RootElement;
        BaseTheme theme = new(name);
        if (ThemeDocument.ReadBase(root) is { } baseName)
        {
            BaseTheme parent = Get(baseName);
            theme.Dark = parent.Dark;
            foreach (ThemeSection section in Enum.GetValues<ThemeSection>())
            {
                foreach ((string key, BaseValue value) in parent[section])
                {
                    theme[section][key] = value;
                }
            }
        }

        if (root.TryGetProperty("dark", out JsonElement dark) && dark.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            theme.Dark = dark.GetBoolean();
        }

        foreach (ThemeSection section in Enum.GetValues<ThemeSection>())
        {
            foreach ((string key, string value) in ThemeDocument.ReadSection(root, section))
            {
                theme[section][key] = new BaseValue(value, name);
            }
        }

        lock (s_cache)
        {
            s_cache[name] = theme;
        }

        return theme;
    }
}

/// <summary>
///  The theme being edited: a built-in base theme and the values that replace or add to it. It is written as a theme
///  file with <c>"base"</c>, so that it only holds what differs (docs/THEMES.md); <see cref="ToJson(bool)"/> can also
///  write a standalone theme with every value.
/// </summary>
internal sealed class ThemeDocument
{
    private string _name = "my-theme";
    private string _baseName = "windows11-light";
    private bool? _dark;
    private readonly Dictionary<ThemeSection, OrderedDictionary<string, string>> _overrides = Enum.GetValues<ThemeSection>()
        .ToDictionary(s => s, _ => new OrderedDictionary<string, string>(StringComparer.OrdinalIgnoreCase));

    /// <summary>Occurs after any change; <see cref="ThemeChangedEventArgs.Section"/> is null for a change of everything.</summary>
    internal event EventHandler<ThemeChangedEventArgs>? Changed;

    internal string Name
    {
        get => _name;
        set
        {
            value = string.IsNullOrWhiteSpace(value) ? "my-theme" : value.Trim();
            if (value != _name)
            {
                _name = value;
                OnChanged(null);
            }
        }
    }

    internal string BaseName
    {
        get => _baseName;
        set
        {
            BaseTheme.Get(value);
            if (!value.Equals(_baseName, StringComparison.OrdinalIgnoreCase))
            {
                _baseName = value;
                OnChanged(null);
            }
        }
    }

    internal BaseTheme Base => BaseTheme.Get(_baseName);

    /// <summary>The <c>"dark"</c> flag, <see langword="null"/> to keep the base theme's.</summary>
    internal bool? DarkOverride
    {
        get => _dark;
        set
        {
            if (value != _dark)
            {
                _dark = value;
                OnChanged(null);
            }
        }
    }

    internal bool IsDark => _dark ?? Base.Dark;

    internal OrderedDictionary<string, string> Overrides(ThemeSection section) => _overrides[section];

    internal int OverrideCount => _overrides.Values.Sum(d => d.Count);

    /// <summary>The value in use: the override, else the base theme's, else <see langword="null"/>.</summary>
    internal string? Get(ThemeSection section, string key)
        => _overrides[section].TryGetValue(key, out string? value) ? value : Base[section].TryGetValue(key, out BaseValue b) ? b.Value : null;

    internal bool IsOverridden(ThemeSection section, string key) => _overrides[section].ContainsKey(key);

    /// <summary>
    ///  Sets a value. An empty value, or the value of the base theme, removes the override. Returns whether something
    ///  changed.
    /// </summary>
    internal bool Set(ThemeSection section, string key, string? value, bool notify = true)
    {
        OrderedDictionary<string, string> overrides = _overrides[section];
        value = value?.Trim();
        bool remove = string.IsNullOrEmpty(value) || (Base[section].TryGetValue(key, out BaseValue b) && Same(section, b.Value, value));
        bool changed;
        if (remove)
        {
            changed = overrides.Remove(key);
        }
        else
        {
            changed = !overrides.TryGetValue(key, out string? old) || old != value;
            overrides[key] = value!;
        }

        if (changed && notify)
        {
            OnChanged(section);
        }

        return changed;
    }

    /// <summary>Sets several values at once, with one notification.</summary>
    internal void SetMany(ThemeSection section, IEnumerable<KeyValuePair<string, string?>> values)
    {
        bool changed = false;
        foreach ((string key, string? value) in values)
        {
            changed |= Set(section, key, value, notify: false);
        }

        if (changed)
        {
            OnChanged(section);
        }
    }

    internal void Reset(ThemeSection? section = null)
    {
        foreach ((ThemeSection s, OrderedDictionary<string, string> overrides) in _overrides)
        {
            if (section is null || section == s)
            {
                overrides.Clear();
            }
        }

        OnChanged(section);
    }

    /// <summary>All the keys of a section: the base theme's, then the ones only the overrides have.</summary>
    internal IEnumerable<string> Keys(ThemeSection section)
        => Base[section].Keys.Concat(_overrides[section].Keys.Where(k => !Base[section].ContainsKey(k)));

    private static bool Same(ThemeSection section, string a, string b) => section switch
    {
        ThemeSection.Parts => Compact(a) == Compact(b),
        ThemeSection.Palette => string.Equals(a.Replace(" ", ""), b.Replace(" ", ""), StringComparison.OrdinalIgnoreCase),
        _ => a == b,
    };

    /// <summary>A JSON value without its formatting, to compare two of them.</summary>
    internal static string Compact(string json)
    {
        try
        {
            return JsonNode.Parse(json, documentOptions: BaseTheme.JsonOptions)?.ToJsonString() ?? "null";
        }
        catch (JsonException)
        {
            return json;
        }
    }

    private void OnChanged(ThemeSection? section) => Changed?.Invoke(this, new ThemeChangedEventArgs(section));

    // -------------------------------------------------------------------------------------------------------------
    // Colors
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The color a palette reference stands for, as the theme engine resolves it (<c>#RRGGBB</c>, <c>#AARRGGBB</c>,
    ///  <c>@Name</c>, a palette or known color name, <c>/NN%</c> opacity; <c>system:Name, fallback</c> is the fallback:
    ///  the desktop's colors are only known on Windows). <see langword="null"/> when it does not resolve.
    /// </summary>
    internal Color? ResolveColor(string? value, int depth = 0)
    {
        if (string.IsNullOrWhiteSpace(value) || depth > 16)
        {
            return null;
        }

        value = value.Trim();
        if (value.StartsWith("system:", StringComparison.OrdinalIgnoreCase))
        {
            int comma = value.IndexOf(',');
            return comma < 0 ? null : ResolveColor(value[(comma + 1)..], depth + 1);
        }

        int? opacity = null;
        int slash = value.LastIndexOf('/');
        if (slash > 0 && value.EndsWith('%')
            && int.TryParse(value.AsSpan(slash + 1, value.Length - slash - 2), NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent))
        {
            opacity = Math.Clamp(percent, 0, 100);
            value = value[..slash];
        }

        Color? color;
        if (value.StartsWith('@'))
        {
            color = ResolveColor(Get(ThemeSection.Palette, value[1..]), depth + 1);
        }
        else if (value.StartsWith('#'))
        {
            color = (value.Length is 7 or 9) && uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint argb)
                ? value.Length == 7 ? Color.FromArgb(unchecked((int)(0xFF000000 | argb))) : Color.FromArgb(unchecked((int)argb))
                : null;
        }
        else if (Get(ThemeSection.Palette, value) is { } named)
        {
            color = ResolveColor(named, depth + 1);
        }
        else if (Enum.TryParse(value, ignoreCase: true, out KnownColor known) && !int.TryParse(value, out _))
        {
            color = Color.FromArgb(Color.FromKnownColor(known).ToArgb());
        }
        else
        {
            color = null;
        }

        if (color is { } c && opacity is { } o)
        {
            color = Color.FromArgb(c.A * o / 100, c.R, c.G, c.B);
        }

        return color;
    }

    /// <summary>The color of the palette entry <paramref name="name"/>.</summary>
    internal Color? PaletteColor(string name) => ResolveColor(Get(ThemeSection.Palette, name));

    /// <summary>
    ///  The palette colors and the parts that use the palette color <paramref name="name"/> (<c>@Name</c> or the bare
    ///  name), or the parts that use the image <paramref name="name"/>.
    /// </summary>
    internal IEnumerable<string> UsedBy(ThemeSection section, string name)
    {
        if (section == ThemeSection.Palette)
        {
            foreach (string key in Keys(ThemeSection.Palette))
            {
                if (Get(ThemeSection.Palette, key) is { } value && References(value, name))
                {
                    yield return key;
                }
            }
        }

        if (section is ThemeSection.Palette or ThemeSection.Images)
        {
            string quoted = $"\"{name}\"";
            foreach (string key in Keys(ThemeSection.Parts))
            {
                string? value = Get(ThemeSection.Parts, key);
                if (value is not null && (section == ThemeSection.Images ? value.Contains(quoted, StringComparison.OrdinalIgnoreCase) : ReferencesInJson(value, name)))
                {
                    yield return key;
                }
            }
        }
    }

    /// <summary>Whether a color reference names <paramref name="name"/>: "@Name", "@Name/40%", "Name", "system:X, @Name".</summary>
    private static bool References(string value, string name)
    {
        foreach (string piece in value.Split(','))
        {
            string text = piece.Trim();
            int slash = text.LastIndexOf('/');
            if (slash > 0 && text.EndsWith('%'))
            {
                text = text[..slash];
            }

            if (text.StartsWith('@'))
            {
                text = text[1..];
            }

            if (text.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ReferencesInJson(string json, string name)
    {
        int index = 0;
        string at = "@" + name;
        while ((index = json.IndexOf(at, index, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            int end = index + at.Length;
            if (end >= json.Length || !(char.IsLetterOrDigit(json[end]) || json[end] == '.'))
            {
                return true;
            }

            index = end;
        }

        return false;
    }

    internal static string ToHex(Color color)
        => color.A == 255 ? $"#{color.R:X2}{color.G:X2}{color.B:X2}" : $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    // -------------------------------------------------------------------------------------------------------------
    // Reading and writing
    // -------------------------------------------------------------------------------------------------------------

    internal static string? ReadBase(JsonElement root)
        => (root.TryGetProperty("base", out JsonElement b) || root.TryGetProperty("basedOn", out b)) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;

    /// <summary>The entries of a section of a theme file, as text (parts: their JSON).</summary>
    internal static IEnumerable<KeyValuePair<string, string>> ReadSection(JsonElement root, ThemeSection section)
    {
        string[] members = section switch
        {
            ThemeSection.Palette => ["palette", "colors"],
            ThemeSection.Metrics => ["metrics"],
            ThemeSection.Fonts => ["fonts"],
            ThemeSection.Animations => ["animations"],
            ThemeSection.Parts => ["parts", "styles"],
            ThemeSection.Images => ["images"],
            _ => ["info"],
        };

        foreach (string member in members)
        {
            if (root.TryGetProperty(member, out JsonElement element) && element.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    string text = section == ThemeSection.Parts || property.Value.ValueKind != JsonValueKind.String
                        ? property.Value.GetRawText()
                        : property.Value.GetString() ?? string.Empty;
                    yield return new(property.Name, text);
                }
            }
        }
    }

    /// <summary>Replaces this document with the theme <paramref name="json"/> (a theme file).</summary>
    /// <exception cref="JsonException">The text is not JSON.</exception>
    /// <exception cref="InvalidDataException">The base theme is not a built-in theme.</exception>
    internal void Load(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json, BaseTheme.JsonOptions);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("A theme is a JSON object.");
        }

        string baseName = ReadBase(root) ?? "windows11-light";
        if (!Application.BuiltInThemes.Contains(baseName, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"The base theme '{baseName}' is not a built-in theme.");
        }

        _baseName = baseName;
        _name = root.TryGetProperty("name", out JsonElement n) && n.GetString() is { Length: > 0 } name ? name : "my-theme";
        _dark = root.TryGetProperty("dark", out JsonElement d) && d.ValueKind is JsonValueKind.True or JsonValueKind.False ? d.GetBoolean() : null;
        foreach ((ThemeSection section, OrderedDictionary<string, string> overrides) in _overrides)
        {
            overrides.Clear();
            foreach ((string key, string value) in ReadSection(root, section))
            {
                // Values equal to the base theme's are not overrides.
                Set(section, key, value, notify: false);
            }
        }

        OnChanged(null);
    }

    /// <summary>
    ///  The theme file: <c>name</c>, <c>base</c>, <c>dark</c> and the overrides; with <paramref name="standalone"/>,
    ///  a theme without a base that has every value of the base chain.
    /// </summary>
    internal string ToJson(bool standalone = false)
    {
        using MemoryStream buffer = new();
        using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            writer.WriteStartObject();
            writer.WriteString("name", _name);
            if (!standalone)
            {
                writer.WriteString("base", _baseName);
            }

            if (_dark is { } dark || standalone)
            {
                writer.WriteBoolean("dark", _dark ?? Base.Dark);
            }

            (ThemeSection Section, string Member)[] order =
            [
                (ThemeSection.Info, "info"),
                (ThemeSection.Palette, "palette"),
                (ThemeSection.Animations, "animations"),
                (ThemeSection.Fonts, "fonts"),
                (ThemeSection.Metrics, "metrics"),
                (ThemeSection.Parts, "parts"),
                (ThemeSection.Images, "images"),
            ];
            foreach ((ThemeSection section, string member) in order)
            {
                IEnumerable<KeyValuePair<string, string>> entries = standalone
                    ? Keys(section).Select(k => new KeyValuePair<string, string>(k, Get(section, k)!))
                    : _overrides[section];
                List<KeyValuePair<string, string>> list = entries.ToList();
                if (list.Count == 0)
                {
                    continue;
                }

                writer.WriteStartObject(member);
                foreach ((string key, string value) in list)
                {
                    switch (section)
                    {
                        case ThemeSection.Metrics when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number):
                            writer.WriteNumber(key, number);
                            break;
                        case ThemeSection.Parts:
                            writer.WritePropertyName(key);
                            JsonNode? node = JsonNode.Parse(value, documentOptions: BaseTheme.JsonOptions);
                            if (node is null)
                            {
                                writer.WriteNullValue();
                            }
                            else
                            {
                                node.WriteTo(writer);
                            }

                            break;
                        default:
                            writer.WriteString(key, value);
                            break;
                    }
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}

internal sealed class ThemeChangedEventArgs(ThemeSection? section) : EventArgs
{
    /// <summary>The section that changed, or <see langword="null"/> when the whole theme may have changed.</summary>
    internal ThemeSection? Section { get; } = section;
}
