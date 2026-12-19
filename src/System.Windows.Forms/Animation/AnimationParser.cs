// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Animation;

/// <summary>The CSS subset of <see cref="Animation.Parse(string)"/> and <see cref="Animation.ParseKeyframes(string)"/>.</summary>
internal static class AnimationParser
{
    private static readonly object s_lock = new();
    private static Dictionary<string, Animation>? s_registry;

    private static Dictionary<string, Animation> Registry
    {
        get
        {
            if (s_registry is null)
            {
                Dictionary<string, Animation> registry = new(StringComparer.OrdinalIgnoreCase);
                foreach (Animation animation in Animations.All)
                {
                    registry[animation.Name] = animation;
                }

                s_registry = registry;
            }

            return s_registry;
        }
    }

    internal static void Register(Animation animation)
    {
        lock (s_lock)
        {
            Registry[animation.Name] = animation;
        }
    }

    internal static Animation? Find(string name)
    {
        lock (s_lock)
        {
            return Registry.TryGetValue(name.Trim(), out Animation? animation) ? animation : null;
        }
    }

    /// <summary>Splits <paramref name="text"/> at <paramref name="separator"/> outside parentheses.</summary>
    internal static List<string> SplitTopLevel(string text, char separator)
    {
        List<string> parts = [];
        int depth = 0, start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '(')
            {
                depth++;
            }
            else if (c == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (depth == 0 && (separator == ' ' ? char.IsWhiteSpace(c) : c == separator))
            {
                if (i > start)
                {
                    parts.Add(text[start..i].Trim());
                }

                start = i + 1;
            }
        }

        if (start < text.Length)
        {
            parts.Add(text[start..].Trim());
        }

        parts.RemoveAll(p => p.Length == 0);
        return parts;
    }

    /// <summary>The text of a shorthand without <c>animation:</c> and the final semicolon.</summary>
    private static string ShorthandText(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        string text = css.Trim().TrimEnd(';');
        if (text.StartsWith("animation:", StringComparison.OrdinalIgnoreCase))
        {
            text = text["animation:".Length..].Trim();
        }

        return text;
    }

    /// <summary>The list form of the shorthand: one animation per comma-separated item.</summary>
    internal static List<Animation> ParseList(string css)
    {
        string text = ShorthandText(css);
        List<string> items = SplitTopLevel(text, ',');
        if (items.Count == 0)
        {
            throw new FormatException($"No animation in '{css}'.");
        }

        List<Animation> animations = new(items.Count);
        foreach (string item in items)
        {
            animations.Add(ParseShorthand(item));
        }

        return animations;
    }

    internal static Animation ParseShorthand(string css)
    {
        string text = ShorthandText(css);
        if (SplitTopLevel(text, ',').Count > 1)
        {
            throw new FormatException("A list of animations: use Animation.ParseList (Animate(string) plays lists).");
        }

        Animation? baseAnimation = null;
        TimeSpan? duration = null, delay = null;
        Easing? easing = null;
        double? iterations = null;
        AnimationDirection? direction = null;
        AnimationFillMode? fill = null;
        AnimationComposition? composition = null;
        foreach (string token in SplitTopLevel(text, ' '))
        {
            string t = token.ToLowerInvariant();
            if (TryParseTime(t, out TimeSpan time))
            {
                if (duration is null)
                {
                    duration = time;
                }
                else if (delay is null)
                {
                    delay = time;
                }
                else
                {
                    throw new FormatException($"Too many times in '{css}'.");
                }

                continue;
            }

            switch (t)
            {
                case "infinite":
                    iterations = double.PositiveInfinity;
                    continue;
                case "normal" when direction is null:
                    direction = AnimationDirection.Normal;
                    continue;
                case "reverse":
                    direction = AnimationDirection.Reverse;
                    continue;
                case "alternate":
                    direction = AnimationDirection.Alternate;
                    continue;
                case "alternate-reverse":
                    direction = AnimationDirection.AlternateReverse;
                    continue;
                case "none" when fill is null:
                    fill = AnimationFillMode.None;
                    continue;
                case "forwards":
                    fill = AnimationFillMode.Forwards;
                    continue;
                case "backwards":
                    fill = AnimationFillMode.Backwards;
                    continue;
                case "both":
                    fill = AnimationFillMode.Both;
                    continue;
                case "running" or "paused":
                    continue;
                case "replace":
                    composition = AnimationComposition.Replace;
                    continue;
                case "add":
                    composition = AnimationComposition.Add;
                    continue;
                case "accumulate":
                    composition = AnimationComposition.Accumulate;
                    continue;
            }

            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double count))
            {
                if (count < 0)
                {
                    throw new FormatException($"Negative iteration count in '{css}'.");
                }

                iterations = count;
                continue;
            }

            if (Easing.TryParse(t, out Easing? parsed))
            {
                easing = parsed;
                continue;
            }

            if (baseAnimation is null && Find(token) is { } found)
            {
                baseAnimation = found;
                continue;
            }

            throw new FormatException($"Unknown animation or value '{token}' in '{css}'.");
        }

        if (baseAnimation is null)
        {
            throw new FormatException($"No animation name in '{css}'.");
        }

        return baseAnimation with
        {
            Duration = duration ?? baseAnimation.Duration,
            Delay = delay ?? baseAnimation.Delay,
            Easing = easing ?? baseAnimation.Easing,
            IterationCount = iterations ?? baseAnimation.IterationCount,
            Direction = direction ?? baseAnimation.Direction,
            FillMode = fill ?? baseAnimation.FillMode,
            Composition = composition ?? baseAnimation.Composition,
        };
    }

    internal static bool TryParseTime(string text, out TimeSpan time)
    {
        time = default;
        double factor;
        string number;
        if (text.EndsWith("ms", StringComparison.Ordinal))
        {
            factor = 1;
            number = text[..^2];
        }
        else if (text.EndsWith('s'))
        {
            factor = 1000;
            number = text[..^1];
        }
        else
        {
            return false;
        }

        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || !double.IsFinite(value))
        {
            return false;
        }

        time = TimeSpan.FromMilliseconds(value * factor);
        return true;
    }

    // ---------------------------------------------------------------------------------------------------------
    // @keyframes
    // ---------------------------------------------------------------------------------------------------------

    internal static Animation ParseKeyframesRule(string css)
    {
        ArgumentNullException.ThrowIfNull(css);
        string text = StripComments(css).Trim();
        if (!text.StartsWith("@keyframes", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException("A keyframes rule starts with '@keyframes'.");
        }

        int open = text.IndexOf('{');
        int close = text.LastIndexOf('}');
        if (open < 0 || close < open)
        {
            throw new FormatException("A keyframes rule needs a block in braces.");
        }

        string name = text["@keyframes".Length..open].Trim().Trim('"', '\'');
        if (name.Length == 0)
        {
            throw new FormatException("A keyframes rule needs a name.");
        }

        string body = text[(open + 1)..close];
        List<Keyframe> keyframes = [];
        int position = 0;
        while (position < body.Length)
        {
            int blockOpen = body.IndexOf('{', position);
            if (blockOpen < 0)
            {
                if (body[position..].Trim().Length > 0)
                {
                    throw new FormatException("Unexpected text after the last keyframe.");
                }

                break;
            }

            int blockClose = body.IndexOf('}', blockOpen);
            if (blockClose < 0)
            {
                throw new FormatException("A keyframe block is not closed.");
            }

            string selectors = body[position..blockOpen].Trim();
            string declarations = body[(blockOpen + 1)..blockClose];
            Keyframe template = ParseDeclarations(declarations);
            foreach (string selector in selectors.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                double offset = selector.ToLowerInvariant() switch
                {
                    "from" => 0,
                    "to" => 1,
                    _ when selector.EndsWith('%') && double.TryParse(selector[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out double percent)
                        && percent is >= 0 and <= 100 => percent / 100,
                    _ => throw new FormatException($"'{selector}' is not a keyframe selector."),
                };
                keyframes.Add(template with { Offset = offset });
            }

            position = blockClose + 1;
        }

        if (keyframes.Count == 0)
        {
            throw new FormatException("A keyframes rule needs at least one keyframe.");
        }

        return new Animation(name, keyframes);
    }

    private static string StripComments(string css)
    {
        while (css.IndexOf("/*", StringComparison.Ordinal) is int start and >= 0)
        {
            int end = css.IndexOf("*/", start + 2, StringComparison.Ordinal);
            css = end < 0 ? css[..start] : css[..start] + css[(end + 2)..];
        }

        return css;
    }

    /// <summary>Parses the declarations of a keyframe block (the offset is set by the caller).</summary>
    internal static Keyframe ParseDeclarations(string declarations)
    {
        Keyframe keyframe = new(0);
        foreach (string declaration in SplitTopLevel(declarations, ';'))
        {
            int colon = declaration.IndexOf(':');
            if (colon <= 0)
            {
                throw new FormatException($"'{declaration}' is not a declaration.");
            }

            string property = declaration[..colon].Trim().ToLowerInvariant();
            string value = declaration[(colon + 1)..].Trim();
            switch (property)
            {
                case "opacity":
                    keyframe = keyframe with { Opacity = Math.Clamp(ParseNumberOrPercent(value), 0, 1) };
                    break;
                case "transform":
                    keyframe = ParseTransform(keyframe, value);
                    break;
                case "translate":
                    keyframe = ParseTransform(keyframe, $"translate({string.Join(',', SplitTopLevel(value, ' '))})");
                    break;
                case "scale":
                    keyframe = ParseTransform(keyframe, $"scale({string.Join(',', SplitTopLevel(value, ' '))})");
                    break;
                case "rotate":
                    keyframe = ParseTransform(keyframe, $"rotate({value})");
                    break;
                case "transform-origin":
                    keyframe = keyframe with { Origin = ParseOrigin(value) };
                    break;
                case "background-color" or "background":
                    keyframe = keyframe with { BackColor = ParseColor(value) };
                    break;
                case "color":
                    keyframe = keyframe with { ForeColor = ParseColor(value) };
                    break;
                case "clip-path":
                    keyframe = keyframe with { Clip = ParseInset(value) };
                    break;
                case "width":
                    keyframe = keyframe with { WidthFactor = ParsePercentFactor(value) };
                    break;
                case "height":
                    keyframe = keyframe with { HeightFactor = ParsePercentFactor(value) };
                    break;
                case "animation-timing-function":
                    keyframe = keyframe with { Easing = Easing.Parse(value) };
                    break;
                default:
                    throw new FormatException($"The property '{property}' cannot be animated (docs/ANIMATIONS.md lists the supported ones).");
            }
        }

        return keyframe;
    }

    private static Keyframe ParseTransform(Keyframe keyframe, string value)
    {
        if (value.Trim().Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return keyframe with { Translate = PointF.Empty, TranslateRelative = PointF.Empty, Scale = new SizeF(1, 1), Rotate = 0 };
        }

        float tx = 0, ty = 0, rx = 0, ry = 0, sx = 1, sy = 1;
        bool translate = false, relative = false, scale = false;
        double rotate = 0;
        bool rotated = false;
        foreach (string function in SplitTopLevel(value, ' '))
        {
            int open = function.IndexOf('(');
            if (open <= 0 || !function.EndsWith(')'))
            {
                throw new FormatException($"'{function}' is not a transform function.");
            }

            string name = function[..open].Trim().ToLowerInvariant();
            string[] args = function[(open + 1)..^1].Split(',', StringSplitOptions.TrimEntries);
            switch (name)
            {
                case "translate":
                    AddLength(args[0], ref tx, ref rx);
                    if (args.Length > 1)
                    {
                        AddLength(args[1], ref ty, ref ry);
                    }

                    break;
                case "translatex":
                    AddLength(args[0], ref tx, ref rx);
                    break;
                case "translatey":
                    AddLength(args[0], ref ty, ref ry);
                    break;
                case "scale":
                    float s0 = (float)ParseNumberOrPercent(args[0]);
                    sx *= s0;
                    sy *= args.Length > 1 ? (float)ParseNumberOrPercent(args[1]) : s0;
                    scale = true;
                    break;
                case "scalex":
                    sx *= (float)ParseNumberOrPercent(args[0]);
                    scale = true;
                    break;
                case "scaley":
                    sy *= (float)ParseNumberOrPercent(args[0]);
                    scale = true;
                    break;
                case "rotate" or "rotatez":
                    rotate += ParseAngle(args[0]);
                    rotated = true;
                    break;
                default:
                    throw new FormatException($"The transform function '{name}' is not supported.");
            }
        }

        if (translate)
        {
            keyframe = keyframe with { Translate = new PointF(tx, ty) };
        }

        if (relative)
        {
            keyframe = keyframe with { TranslateRelative = new PointF(rx, ry) };
        }

        if (scale)
        {
            keyframe = keyframe with { Scale = new SizeF(sx, sy) };
        }

        if (rotated)
        {
            keyframe = keyframe with { Rotate = rotate };
        }

        return keyframe;

        void AddLength(string text, ref float pixels, ref float fraction)
        {
            text = text.Trim().ToLowerInvariant();
            if (text.EndsWith('%'))
            {
                fraction += (float)(ParseNumber(text[..^1]) / 100);
                relative = true;
            }
            else
            {
                pixels += (float)ParseNumber(text.EndsWith("px", StringComparison.Ordinal) ? text[..^2] : text);
                translate = true;
            }
        }
    }

    private static double ParseAngle(string text)
    {
        text = text.Trim().ToLowerInvariant();
        if (text.EndsWith("deg", StringComparison.Ordinal))
        {
            return ParseNumber(text[..^3]);
        }

        if (text.EndsWith("grad", StringComparison.Ordinal))
        {
            return ParseNumber(text[..^4]) * 0.9;
        }

        if (text.EndsWith("rad", StringComparison.Ordinal))
        {
            return ParseNumber(text[..^3]) * 180 / Math.PI;
        }

        if (text.EndsWith("turn", StringComparison.Ordinal))
        {
            return ParseNumber(text[..^4]) * 360;
        }

        double value = ParseNumber(text);
        return value == 0 ? 0 : throw new FormatException($"'{text}' is not an angle.");
    }

    private static PointF ParseOrigin(string value)
    {
        List<string> parts = SplitTopLevel(value.ToLowerInvariant(), ' ');
        float x = 0.5f, y = 0.5f;
        for (int i = 0; i < parts.Count && i < 2; i++)
        {
            string p = parts[i];
            switch (p)
            {
                case "left":
                    x = 0;
                    break;
                case "right":
                    x = 1;
                    break;
                case "top":
                    y = 0;
                    break;
                case "bottom":
                    y = 1;
                    break;
                case "center":
                    break;
                default:
                    float f = (float)ParsePercentFactor(p);
                    if (i == 0)
                    {
                        x = f;
                    }
                    else
                    {
                        y = f;
                    }

                    break;
            }
        }

        return new PointF(x, y);
    }

    private static RectangleF ParseInset(string value)
    {
        value = value.Trim().ToLowerInvariant();
        if (value == "none")
        {
            return new RectangleF(0, 0, 1, 1);
        }

        if (!value.StartsWith("inset(", StringComparison.Ordinal) || !value.EndsWith(')'))
        {
            throw new FormatException("Only clip-path: inset(...) is supported.");
        }

        List<string> parts = SplitTopLevel(value[6..^1].Replace(',', ' '), ' ');
        double[] v = [.. parts.Select(p => p == "0" ? 0 : ParsePercentFactor(p))];
        (double top, double right, double bottom, double left) = v.Length switch
        {
            1 => (v[0], v[0], v[0], v[0]),
            2 => (v[0], v[1], v[0], v[1]),
            3 => (v[0], v[1], v[2], v[1]),
            4 => (v[0], v[1], v[2], v[3]),
            _ => throw new FormatException("inset() takes one to four values."),
        };
        return new RectangleF((float)left, (float)top, (float)Math.Max(0, 1 - left - right), (float)Math.Max(0, 1 - top - bottom));
    }

    private static double ParsePercentFactor(string text)
    {
        text = text.Trim();
        return text.EndsWith('%')
            ? ParseNumber(text[..^1]) / 100
            : throw new FormatException($"'{text}' must be a percentage.");
    }

    private static double ParseNumberOrPercent(string text)
    {
        text = text.Trim();
        return text.EndsWith('%') ? ParseNumber(text[..^1]) / 100 : ParseNumber(text);
    }

    private static double ParseNumber(string text)
        => double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)
            ? value
            : throw new FormatException($"'{text}' is not a number.");

    /// <summary>
    ///  A CSS color: <c>#rgb</c>, <c>#rgba</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, <c>rgb()</c>/<c>rgba()</c>, a named
    ///  color, a system color name ("Highlight"), <c>transparent</c>, or <c>theme(Name)</c>/<c>accent</c> for a color of
    ///  the theme palette.
    /// </summary>
    internal static Color ParseColor(string value)
    {
        string text = value.Trim();
        string lower = text.ToLowerInvariant();
        if (lower == "accent")
        {
            return Animations.ThemeColor("Accent");
        }

        if (lower.StartsWith("theme(", StringComparison.Ordinal) && lower.EndsWith(')'))
        {
            return Animations.ThemeColor(text[6..^1].Trim());
        }

        if (text.StartsWith('#'))
        {
            string hex = text[1..];
            if (hex.Length is 3 or 4)
            {
                hex = string.Concat(hex.Select(c => new string(c, 2)));
            }

            if (hex.Length is 6 or 8 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgba))
            {
                return hex.Length == 6
                    ? Color.FromArgb(255, (int)(rgba >> 16) & 255, (int)(rgba >> 8) & 255, (int)rgba & 255)
                    : Color.FromArgb((int)rgba & 255, (int)(rgba >> 24) & 255, (int)(rgba >> 16) & 255, (int)(rgba >> 8) & 255);
            }

            throw new FormatException($"'{value}' is not a color.");
        }

        if ((lower.StartsWith("rgb(", StringComparison.Ordinal) || lower.StartsWith("rgba(", StringComparison.Ordinal)) && lower.EndsWith(')'))
        {
            int open = lower.IndexOf('(');
            List<string> parts = SplitTopLevel(lower[(open + 1)..^1].Replace(',', ' ').Replace('/', ' '), ' ');
            if (parts.Count is not (3 or 4))
            {
                throw new FormatException($"'{value}' is not a color.");
            }

            int Channel(string p) => (int)Math.Round(Math.Clamp(p.EndsWith('%') ? ParseNumber(p[..^1]) * 2.55 : ParseNumber(p), 0, 255));
            int alpha = parts.Count == 4 ? (int)Math.Round(Math.Clamp(ParseNumberOrPercent(parts[3]), 0, 1) * 255) : 255;
            return Color.FromArgb(alpha, Channel(parts[0]), Channel(parts[1]), Channel(parts[2]));
        }

        if (lower == "transparent")
        {
            return Color.Transparent;
        }

        Color named = Color.FromName(text);
        return named.IsKnownColor ? named : throw new FormatException($"'{value}' is not a color.");
    }
}
