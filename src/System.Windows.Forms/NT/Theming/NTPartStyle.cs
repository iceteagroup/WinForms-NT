// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Globalization;
using System.Text.Json;

namespace System.Windows.Forms;

/// <summary>Shapes a part background can have.</summary>
internal enum NTShape
{
    None,
    Rectangle,
    Ellipse,

    /// <summary>A rectangle with a pointer (the trackbar thumbs): the pointer is on the named side.</summary>
    PointerUp,
    PointerDown,
    PointerLeft,
    PointerRight,
}

/// <summary>Glyphs a part can draw, centered in its (inset) bounds.</summary>
internal enum NTGlyph
{
    None,
    Check,
    Dash,
    Square,
    Dot,
    ArrowUp,
    ArrowDown,
    ArrowLeft,
    ArrowRight,
    ChevronUp,
    ChevronDown,
    ChevronLeft,
    ChevronRight,
    Close,
    Minimize,
    Maximize,
    Restore,
    Help,
    Plus,
    Minus,
    SizeGrip,
    GripperHorizontal,
    GripperVertical,
    Ticks,

    // Pictograms, drawn by NTIconPainter.
    First,
    Last,
    Trash,
    Pencil,
    Printer,
    Magnifier,
    Page,
    PagesTwo,
    PagesThree,
    PagesFour,
    PagesSix,
    Categorized,
    Alphabetical,
    PropertyPage,
    PropertyList,
    Lightning,
    Picture,
    PictureError,
    ErrorCircle,
    OverflowDown,
    OverflowRight,
    SizeGripLines,
}

/// <summary>Classic 3D borders (DrawEdge).</summary>
internal enum NTEdgeStyle
{
    /// <summary>The flat border of the style (border color and width).</summary>
    Flat,
    Raised3D,
    Sunken3D,
    Etched,
    Bump,
}

/// <summary>Sides of a border.</summary>
[Flags]
internal enum NTSides
{
    None = 0,
    Left = 1,
    Top = 2,
    Right = 4,
    Bottom = 8,
    All = Left | Top | Right | Bottom,
}

/// <summary>
///  The look of a visual style element (class/part/state) in a theme. All members are optional: a record is merged
///  over the less specific records of the same element (see <see cref="NTThemeDefinition.GetPart"/>). Colors are
///  color references resolved by the theme palette (see <see cref="NTThemeDefinition.ParseColor"/>).
/// </summary>
/// <remarks>
///  <para>JSON members (all optional):</para>
///  <code>
///  shape          "rect" | "ellipse" | "pointerUp" | "pointerDown" | "pointerLeft" | "pointerRight" | "none"
///  inset          int or [left, top, right, bottom]: shrinks the bounds before drawing
///  size           [width, height]: the part size (GetPartSize), the shape is centered at this size when "fixedSize"
///  fixedSize      bool: draw the shape at "size", centered in the bounds (check boxes, radio buttons)
///  fill, fillEnd  colors (vertical gradient when fillEnd is set)
///  border         color; borderWidth int; borderSides "left,top,right,bottom"; radius int (rounded corners)
///  glyph          a NTGlyph name; glyphColor; glyphSize int (box size, 0 = fit); glyphThickness number
///  image          base64 PNG; imageMargins [l, t, r, b] for 9-slice stretching
///  textColor      color of the text (DrawText, GetColor(TextColor))
///  contentMargins [l, t, r, b] (GetBackgroundContentRectangle, GetMargins(ContentMargins))
///  colors / integers / booleans / enums / margins / points / strings
///                 { "PropertyName": value }: answers of GetColor/GetInteger... (names of the VisualStyles enums)
///  shadows        [ { "inner": bool, "x", "y", "blur", "color" }, ... ]: soft shadows outside (raised) or inside
///                 (inset) the shape; outside ones need an inset to have room in the bounds
///  layers         [ style, ... ]: drawn after this one, with the same bounds
///  </code>
/// </remarks>
internal sealed class NTPartStyle
{
    internal static readonly NTPartStyle Empty = new();

    internal NTShape? Shape { get; init; }
    internal Padding? Inset { get; init; }
    internal Size? Size { get; init; }
    internal bool? FixedSize { get; init; }
    internal string? Fill { get; init; }
    internal string? FillEnd { get; init; }

    /// <summary>The gradient angle in degrees (90 = top to bottom, the default; 0 = left to right).</summary>
    internal float? FillAngle { get; init; }

    /// <summary>A classic 3D border drawn instead of the flat one (raised3d, sunken3d, etched, bump, flat).</summary>
    internal NTEdgeStyle? EdgeStyle { get; init; }
    internal string? Border { get; init; }
    internal int? BorderWidth { get; init; }
    internal NTSides? BorderSides { get; init; }
    internal int? Radius { get; init; }
    internal NTGlyph? Glyph { get; init; }
    internal string? GlyphColor { get; init; }
    internal int? GlyphSize { get; init; }
    internal float? GlyphThickness { get; init; }
    internal string? Image { get; init; }
    internal Padding? ImageMargins { get; init; }
    internal string? TextColor { get; init; }

    // Color and image members: null = not set (inherited), "" = explicitly none (JSON null).
    internal Padding? ContentMargins { get; init; }
    internal IReadOnlyDictionary<string, string>? Properties { get; init; }
    internal IReadOnlyList<NTPartStyle>? Layers { get; init; }

    /// <summary>Soft shadows of the shape (<see cref="NTSoftShadow"/>); an empty list: explicitly none.</summary>
    internal IReadOnlyList<NTShadow>? Shadows { get; init; }

    /// <summary>Returns a record with the members of <paramref name="other"/> replacing those of this record.</summary>
    internal NTPartStyle MergeWith(NTPartStyle other)
    {
        if (ReferenceEquals(this, Empty))
        {
            return other;
        }

        Dictionary<string, string>? properties = null;
        if (Properties is not null || other.Properties is not null)
        {
            properties = new(StringComparer.OrdinalIgnoreCase);
            foreach (IReadOnlyDictionary<string, string>? source in (ReadOnlySpan<IReadOnlyDictionary<string, string>?>)[Properties, other.Properties])
            {
                if (source is not null)
                {
                    foreach (KeyValuePair<string, string> pair in source)
                    {
                        properties[pair.Key] = pair.Value;
                    }
                }
            }
        }

        return new NTPartStyle
        {
            Shape = other.Shape ?? Shape,
            Inset = other.Inset ?? Inset,
            Size = other.Size ?? Size,
            FixedSize = other.FixedSize ?? FixedSize,
            Fill = other.Fill ?? Fill,
            FillEnd = other.FillEnd ?? (other.Fill is null ? FillEnd : null),
            FillAngle = other.FillAngle ?? (other.Fill is null ? FillAngle : null),
            EdgeStyle = other.EdgeStyle ?? EdgeStyle,
            Border = other.Border ?? Border,
            BorderWidth = other.BorderWidth ?? BorderWidth,
            BorderSides = other.BorderSides ?? BorderSides,
            Radius = other.Radius ?? Radius,
            Glyph = other.Glyph ?? Glyph,
            GlyphColor = other.GlyphColor ?? GlyphColor,
            GlyphSize = other.GlyphSize ?? GlyphSize,
            GlyphThickness = other.GlyphThickness ?? GlyphThickness,
            Image = other.Image ?? Image,
            ImageMargins = other.ImageMargins ?? ImageMargins,
            TextColor = other.TextColor ?? TextColor,
            // A record that changes the 3D edge without margins gets the margins of that edge.
            ContentMargins = other.ContentMargins ?? (other.EdgeStyle is not null ? null : ContentMargins),
            Properties = properties,
            Layers = other.Layers ?? Layers,
            Shadows = other.Shadows ?? Shadows,
        };
    }

    /// <summary>A property of the "colors"/"integers"/... maps, by the name of the VisualStyles enum member.</summary>
    internal string? GetProperty(string name)
        => Properties is not null && Properties.TryGetValue(name, out string? value) ? value : null;

    internal static NTPartStyle Parse(JsonElement json)
    {
        Dictionary<string, string>? properties = null;
        List<NTPartStyle>? layers = null;
        List<NTShadow>? shadows = null;
        NTShape? shape = null;
        Padding? inset = null, imageMargins = null, contentMargins = null;
        Size? size = null;
        bool? fixedSize = null;
        string? fill = null, fillEnd = null, border = null, glyphColor = null, image = null, textColor = null;
        int? borderWidth = null, radius = null, glyphSize = null;
        float? glyphThickness = null;
        NTSides? sides = null;
        NTGlyph? glyph = null;
        NTEdgeStyle? edge = null;
        float? fillAngle = null;

        foreach (JsonProperty property in json.EnumerateObject())
        {
            JsonElement v = property.Value;
            switch (property.Name.ToLowerInvariant())
            {
                case "shape":
                    shape = ParseEnum<NTShape>(v.GetString(), alias: v.GetString() is "rect" or "rectangle" ? NTShape.Rectangle : null);
                    break;
                case "inset":
                    inset = ParsePadding(v);
                    break;
                case "size":
                    size = new Size(v[0].GetInt32(), v[1].GetInt32());
                    break;
                case "fixedsize":
                    fixedSize = v.GetBoolean();
                    break;
                case "fill":
                    if (v.ValueKind == JsonValueKind.Object)
                    {
                        // { "gradient": [from, to], "angle": 90 } or { "image": name, "margins": [...] }
                        if (v.TryGetProperty("gradient", out JsonElement gradient))
                        {
                            fill = gradient[0].GetString() ?? string.Empty;
                            fillEnd = gradient[1].GetString() ?? string.Empty;
                            fillAngle = v.TryGetProperty("angle", out JsonElement angle) ? angle.GetSingle() : 90;
                        }

                        if (v.TryGetProperty("image", out JsonElement fillImage))
                        {
                            image = fillImage.GetString() ?? string.Empty;
                            imageMargins = v.TryGetProperty("margins", out JsonElement m) ? ParsePadding(m) : imageMargins;
                        }
                    }
                    else
                    {
                        fill = v.GetString() ?? string.Empty;
                    }

                    break;
                case "fillangle":
                    fillAngle = v.GetSingle();
                    break;
                case "fillend":
                    fillEnd = v.GetString() ?? string.Empty;
                    break;
                case "border":
                    if (v.ValueKind == JsonValueKind.Object)
                    {
                        // { "color": c, "width": 1, "radius": 0, "sides": "left,top", "style": "raised3d" }
                        foreach (JsonProperty b in v.EnumerateObject())
                        {
                            switch (b.Name.ToLowerInvariant())
                            {
                                case "color":
                                    border = b.Value.GetString() ?? string.Empty;
                                    break;
                                case "width":
                                    borderWidth = b.Value.GetInt32();
                                    break;
                                case "radius":
                                    radius = b.Value.GetInt32();
                                    break;
                                case "sides":
                                    sides = ParseSides(b.Value.GetString());
                                    break;
                                case "style":
                                    edge = ParseEnum<NTEdgeStyle>(b.Value.GetString());
                                    break;
                            }
                        }
                    }
                    else
                    {
                        border = v.GetString() ?? string.Empty;
                    }

                    break;
                case "borderstyle":
                    edge = ParseEnum<NTEdgeStyle>(v.GetString());
                    break;
                case "borderwidth":
                    borderWidth = v.GetInt32();
                    break;
                case "bordersides":
                    sides = ParseSides(v.GetString());
                    break;
                case "radius":
                    radius = v.GetInt32();
                    break;
                case "glyph":
                    if (v.ValueKind == JsonValueKind.Null)
                    {
                        glyph = NTGlyph.None;
                    }
                    else if (v.ValueKind == JsonValueKind.Object)
                    {
                        // { "kind": "check", "color": c, "size": 11, "thickness": 1.5 }
                        foreach (JsonProperty g in v.EnumerateObject())
                        {
                            switch (g.Name.ToLowerInvariant())
                            {
                                case "kind":
                                    glyph = ParseEnum<NTGlyph>(g.Value.GetString());
                                    break;
                                case "color":
                                    glyphColor = g.Value.GetString() ?? string.Empty;
                                    break;
                                case "size":
                                    glyphSize = g.Value.GetInt32();
                                    break;
                                case "thickness":
                                    glyphThickness = g.Value.GetSingle();
                                    break;
                            }
                        }
                    }
                    else if (Enum.TryParse(v.GetString(), ignoreCase: true, out NTGlyph kind))
                    {
                        glyph = kind;
                    }
                    else
                    {
                        // THEMES.md: "glyph" is the glyph color.
                        glyphColor = v.GetString() ?? string.Empty;
                    }

                    break;
                case "glyphcolor":
                    glyphColor = v.GetString() ?? string.Empty;
                    break;
                case "glyphsize":
                    glyphSize = v.GetInt32();
                    break;
                case "glyphthickness":
                    glyphThickness = v.GetSingle();
                    break;
                case "image":
                    image = v.GetString() ?? string.Empty;
                    break;
                case "imagemargins":
                    imageMargins = ParsePadding(v);
                    break;
                case "textcolor":
                case "text":
                    textColor = v.GetString() ?? string.Empty;
                    break;
                case "contentmargins":
                case "padding":
                    contentMargins = ParsePadding(v);
                    break;
                case "layers":
                    layers = [];
                    foreach (JsonElement layer in v.EnumerateArray())
                    {
                        layers.Add(Parse(layer));
                    }

                    break;
                case "shadows":
                    shadows = [];
                    if (v.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement shadow in v.EnumerateArray())
                        {
                            shadows.Add(NTShadow.Parse(shadow));
                        }
                    }

                    break;
                case "colors":
                case "integers":
                case "booleans":
                case "enums":
                case "margins":
                case "points":
                case "strings":
                case "fonts":
                    properties ??= new(StringComparer.OrdinalIgnoreCase);
                    foreach (JsonProperty p in v.EnumerateObject())
                    {
                        properties[p.Name] = p.Value.ValueKind switch
                        {
                            JsonValueKind.Array => string.Join(',', p.Value.EnumerateArray().Select(e => e.ToString())),
                            _ => p.Value.ToString(),
                        };
                    }

                    break;
                case "comment":
                case "//":
                    break;
                default:
                    throw new InvalidDataException($"Unknown part style member '{property.Name}'.");
            }
        }

        return new NTPartStyle
        {
            Shape = shape,
            Inset = inset,
            Size = size,
            FixedSize = fixedSize,
            Fill = fill,
            FillEnd = fillEnd,
            FillAngle = fillAngle,
            EdgeStyle = edge,
            Border = border,
            BorderWidth = borderWidth,
            BorderSides = sides,
            Radius = radius,
            Glyph = glyph,
            GlyphColor = glyphColor,
            GlyphSize = glyphSize,
            GlyphThickness = glyphThickness,
            Image = image,
            ImageMargins = imageMargins,
            TextColor = textColor,
            ContentMargins = contentMargins,
            Properties = properties,
            Layers = layers,
            Shadows = shadows,
        };
    }

    private static T ParseEnum<T>(string? value, T? alias = null) where T : struct, Enum
        => alias ?? (Enum.TryParse(value, ignoreCase: true, out T result) ? result : throw new InvalidDataException($"Unknown {typeof(T).Name} '{value}'."));

    private static NTSides ParseSides(string? text)
    {
        NTSides sides = NTSides.None;
        foreach (string side in (text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            sides |= ParseEnum<NTSides>(side);
        }

        return sides;
    }

    /// <summary>Parses an int (all sides) or [left, top, right, bottom].</summary>
    internal static Padding ParsePadding(JsonElement json) => json.ValueKind == JsonValueKind.Number
        ? new Padding(json.GetInt32())
        : new Padding(json[0].GetInt32(), json[1].GetInt32(), json[2].GetInt32(), json[3].GetInt32());

    /// <summary>Parses "l,t,r,b" (as stored in <see cref="Properties"/>).</summary>
    internal static Padding? ParsePadding(string? text)
    {
        if (text is null)
        {
            return null;
        }

        int[] values = [.. text.Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture))];
        return values.Length == 1 ? new Padding(values[0]) : new Padding(values[0], values[1], values[2], values[3]);
    }
}
