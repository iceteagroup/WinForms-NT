// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

#nullable disable

using System;
using System.Collections.Generic;
using System.Text;

namespace System.Windows.Forms;

/// <summary>
/// A parsed markup extension: {Name positional, Key=Value}. Values are either strings or nested markup extensions.
/// </summary>
internal sealed class XamlMarkupExtension
{
    public string Name;
    public readonly List<object> Positional = new List<object>();
    public readonly List<KeyValuePair<string, object>> Named = new List<KeyValuePair<string, object>>();

    /// <summary>
    /// Returns true when the attribute value is a markup extension. A literal value
    /// that starts with a brace is written with an empty extension first: "{}{0:N2}".
    /// </summary>
    public static bool IsMarkup(string text)
        => text.Length > 0 && text[0] == '{' && !text.StartsWith("{}", StringComparison.Ordinal);

    /// <summary>
    /// Removes the {} escape from a literal value.
    /// </summary>
    public static string Unescape(string text)
        => text.StartsWith("{}", StringComparison.Ordinal) ? text.Substring(2) : text;

    /// <summary>
    /// Parses the text of a markup extension.
    /// </summary>
    /// <exception cref="FormatException">The text is not a valid markup extension.</exception>
    public static XamlMarkupExtension Parse(string text)
    {
        var pos = 0;
        var extension = ParseExtension(text, ref pos);
        SkipSpaces(text, ref pos);
        if (pos < text.Length)
            throw new FormatException($"Unexpected text after the closing brace in \"{text}\". To use a value that starts with a brace, write {{}} before it.");

        return extension;
    }

    private static XamlMarkupExtension ParseExtension(string text, ref int pos)
    {
        pos++; // {
        SkipSpaces(text, ref pos);

        var start = pos;
        while (pos < text.Length && text[pos] != '}' && text[pos] != ',' && !char.IsWhiteSpace(text[pos]))
            pos++;

        var extension = new XamlMarkupExtension { Name = text.Substring(start, pos - start) };
        if (extension.Name.Length == 0)
            throw new FormatException($"The name of the markup extension is missing in \"{text}\".");

        SkipSpaces(text, ref pos);
        while (pos < text.Length && text[pos] != '}')
        {
            var value = ParseValue(text, ref pos, out var quoted);
            SkipSpaces(text, ref pos);

            if (!quoted && value is string key && pos < text.Length && text[pos] == '=')
            {
                pos++;
                SkipSpaces(text, ref pos);
                extension.Named.Add(new KeyValuePair<string, object>(key, ParseValue(text, ref pos, out _)));
                SkipSpaces(text, ref pos);
            }
            else
            {
                extension.Positional.Add(value);
            }

            if (pos < text.Length && text[pos] == ',')
            {
                pos++;
                SkipSpaces(text, ref pos);
            }
            else if (pos < text.Length && text[pos] != '}')
            {
                throw new FormatException($"A comma is missing in \"{text}\".");
            }
        }

        if (pos >= text.Length)
            throw new FormatException($"The closing brace is missing in \"{text}\".");

        pos++; // }
        return extension;
    }

    private static object ParseValue(string text, ref int pos, out bool quoted)
    {
        quoted = false;
        if (pos < text.Length && text[pos] == '{')
            return ParseExtension(text, ref pos);

        var value = new StringBuilder();
        if (pos < text.Length && text[pos] == '\'')
        {
            quoted = true;
            for (pos++; pos < text.Length && text[pos] != '\''; pos++)
            {
                // only \' and \\ are escapes, other backslashes belong to the value (hh\:mm).
                if (text[pos] == '\\' && pos + 1 < text.Length && (text[pos + 1] == '\'' || text[pos + 1] == '\\'))
                    pos++;

                value.Append(text[pos]);
            }
            if (pos >= text.Length)
                throw new FormatException($"The closing quote is missing in \"{text}\".");

            pos++;
            return value.ToString();
        }

        while (pos < text.Length && text[pos] != ',' && text[pos] != '}' && text[pos] != '=')
            value.Append(text[pos++]);

        return value.ToString().TrimEnd();
    }

    private static void SkipSpaces(string text, ref int pos)
    {
        while (pos < text.Length && char.IsWhiteSpace(text[pos]))
            pos++;
    }
}
