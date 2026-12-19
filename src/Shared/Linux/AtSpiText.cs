// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

namespace System.Windows.Forms.Platform.Linux;

/// <summary>
///  The text segments of the AT-SPI2 Text interface (<c>GetTextAtOffset</c> and its boundary types,
///  <c>GetStringAtOffset</c> and its granularities) on a plain string. Offsets here are UTF-16 code units of the string
///  (the same as the offsets of the text box); AT-SPI2 counts characters (code points), so the bridge converts the
///  offsets of the D-Bus calls with <see cref="ToUtf16"/> and <see cref="ToCodePoints(string, int)"/>. Lines are the
///  lines of the text (separated by line feeds) unless a <c>lineStarts</c> function gives the wrapped lines of the control.
/// </summary>
internal static class AtSpiText
{
    /// <summary>The character (code point) offset of a UTF-16 index; negative values (-1: the end) are kept.</summary>
    public static int ToCodePoints(string text, int index)
    {
        if (index <= 0 || !HasSurrogates(text))
        {
            return index;
        }

        index = Math.Min(index, text.Length);
        int count = 0;
        int i = 0;
        while (i < index)
        {
            bool pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            if (pair && i + 1 >= index)
            {
                break;
            }

            i += pair ? 2 : 1;
            count++;
        }

        return count;
    }

    /// <summary>The UTF-16 index of a character (code point) offset; negative values (-1: the end) are kept.</summary>
    public static int ToUtf16(string text, int offset)
    {
        if (offset <= 0 || !HasSurrogates(text))
        {
            return offset;
        }

        int i = 0;
        while (offset > 0 && i < text.Length)
        {
            i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            offset--;
        }

        return offset > 0 ? i + offset : i;
    }

    /// <summary>The number of characters (code points) of a text.</summary>
    public static int CodePointCount(string text) => HasSurrogates(text) ? ToCodePoints(text, text.Length) : text.Length;

    private static bool HasSurrogates(string text) => text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0;

    /// <summary>A segment with its UTF-16 offsets converted to characters (code points).</summary>
    public static (string Text, int Start, int End) ToCodePoints(string text, (string Text, int Start, int End) segment)
        => (segment.Text, ToCodePoints(text, segment.Start), ToCodePoints(text, segment.End));

    /// <summary>
    ///  The AT-SPI2 text attributes of a run (the names and values of ATK and GTK: family-name, size in points, weight,
    ///  style, underline, strikethrough, fg-color and bg-color as "r,g,b" (0 to 255), invisible, text-position). With
    ///  <paramref name="defaults"/>: only the attributes that differ from them.
    /// </summary>
    public static Dictionary<string, string> Attributes(PlatformTextAttributes a, PlatformTextAttributes? defaults = null)
    {
        Dictionary<string, string> all = new()
        {
            ["family-name"] = a.FontName,
            ["size"] = a.FontSize.ToString("0.##", Globalization.CultureInfo.InvariantCulture),
            ["weight"] = a.FontWeight.ToString(Globalization.CultureInfo.InvariantCulture),
            ["style"] = a.IsItalic ? "italic" : "normal",
            ["underline"] = a.IsUnderline ? "single" : "none",
            ["strikethrough"] = a.IsStrikethrough ? "true" : "false",
            ["fg-color"] = PlatformTextAttributes.ToRgbString(a.ForeColor),
            ["bg-color"] = PlatformTextAttributes.ToRgbString(a.BackColor),
            ["invisible"] = a.IsHidden ? "true" : "false",
            ["text-position"] = a.BaselineShift > 0 ? "super" : a.BaselineShift < 0 ? "sub" : "baseline",
        };

        if (defaults is null)
        {
            return all;
        }

        Dictionary<string, string> defaultValues = Attributes(defaults);
        Dictionary<string, string> differences = [];
        foreach ((string key, string value) in all)
        {
            if (!defaultValues.TryGetValue(key, out string? d) || d != value)
            {
                differences[key] = value;
            }
        }

        return differences;
    }
    // AtspiTextBoundaryType
    public const int BoundaryChar = 0;
    public const int BoundaryWordStart = 1;
    public const int BoundaryWordEnd = 2;
    public const int BoundarySentenceStart = 3;
    public const int BoundarySentenceEnd = 4;
    public const int BoundaryLineStart = 5;
    public const int BoundaryLineEnd = 6;

    // AtspiTextGranularity
    public const int GranularityChar = 0;
    public const int GranularityWord = 1;
    public const int GranularitySentence = 2;
    public const int GranularityLine = 3;
    public const int GranularityParagraph = 4;

    /// <summary>The text between <paramref name="start"/> and <paramref name="end"/> (-1: the end), clamped.</summary>
    public static string Substring(string text, int start, int end)
    {
        if (end < 0 || end > text.Length)
        {
            end = text.Length;
        }

        start = Math.Clamp(start, 0, text.Length);
        return end <= start ? string.Empty : text[start..end];
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '\'' || char.IsSurrogate(c);

    private static List<int> WordStarts(string text)
    {
        List<int> starts = [];
        for (int i = 0; i < text.Length; i++)
        {
            if (IsWordChar(text[i]) && (i == 0 || !IsWordChar(text[i - 1])))
            {
                starts.Add(i);
            }
        }

        return starts;
    }

    private static List<int> WordEnds(string text)
    {
        List<int> ends = [];
        for (int i = 1; i <= text.Length; i++)
        {
            if (IsWordChar(text[i - 1]) && (i == text.Length || !IsWordChar(text[i])))
            {
                ends.Add(i);
            }
        }

        return ends;
    }

    private static List<int> SentenceStarts(string text)
    {
        List<int> starts = [];
        bool atStart = true;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (atStart && !char.IsWhiteSpace(c))
            {
                starts.Add(i);
                atStart = false;
            }

            if (c is '.' or '!' or '?' or '\n' && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])))
            {
                atStart = true;
            }
        }

        return starts;
    }

    private static List<int> SentenceEnds(string text)
    {
        List<int> ends = [];
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '.' or '!' or '?' && (i + 1 == text.Length || char.IsWhiteSpace(text[i + 1])))
            {
                ends.Add(i + 1);
            }
        }

        return ends;
    }

    /// <summary>The starts of the lines after the first one (the offsets after the line feeds).</summary>
    public static List<int> LogicalLineStarts(string text)
    {
        List<int> starts = [];
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                starts.Add(i + 1);
            }
        }

        return starts;
    }

    // The segment [largest boundary <= offset, smallest boundary > offset).
    private static (int Start, int End) Segment(List<int> boundaries, int offset, int length)
    {
        int start = 0;
        int end = length;
        foreach (int b in boundaries)
        {
            if (b <= offset)
            {
                start = b;
            }
            else
            {
                end = b;
                break;
            }
        }

        return (start, end);
    }

    /// <summary>
    ///  <c>GetTextAtOffset</c>: the segment of <paramref name="boundary"/> type that contains <paramref name="offset"/>.
    /// </summary>
    /// <param name="lineStarts">The starts of the lines after the first one (wrapped lines), or <see langword="null"/> for the logical lines.</param>
    public static (string Text, int Start, int End) TextAtOffset(string text, int offset, int boundary, List<int>? lineStarts = null)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        (int start, int end) = boundary switch
        {
            BoundaryChar => offset < text.Length ? (offset, offset + (char.IsHighSurrogate(text[offset]) && offset + 1 < text.Length ? 2 : 1)) : (offset, offset),
            BoundaryWordStart => Segment(WordStarts(text), offset, text.Length),
            BoundaryWordEnd => Segment(WordEnds(text), offset, text.Length),
            BoundarySentenceStart => Segment(SentenceStarts(text), offset, text.Length),
            BoundarySentenceEnd => Segment(SentenceEnds(text), offset, text.Length),
            BoundaryLineStart => Segment(lineStarts ?? LogicalLineStarts(text), offset, text.Length),
            BoundaryLineEnd => LineEndSegment(text, offset, lineStarts),
            _ => (offset, offset),
        };

        return (Substring(text, start, end), start, end);
    }

    // LINE_END: from the end of the previous line (its line feed included) to the end of this one.
    private static (int Start, int End) LineEndSegment(string text, int offset, List<int>? lineStarts)
    {
        (int lineStart, int lineEnd) = Segment(lineStarts ?? LogicalLineStarts(text), offset, text.Length);
        if (lineEnd > lineStart && text[lineEnd - 1] == '\n')
        {
            lineEnd--;
        }

        int start = lineStart > 0 && text[lineStart - 1] == '\n' ? lineStart - 1 : lineStart;
        return (start, lineEnd);
    }

    /// <summary><c>GetTextBeforeOffset</c>: the segment that ends where the segment at <paramref name="offset"/> starts.</summary>
    public static (string Text, int Start, int End) TextBeforeOffset(string text, int offset, int boundary, List<int>? lineStarts = null)
    {
        (_, int start, _) = TextAtOffset(text, offset, boundary, lineStarts);
        if (start <= 0)
        {
            return (string.Empty, 0, 0);
        }

        return TextAtOffset(text, start - 1, boundary, lineStarts);
    }

    /// <summary><c>GetTextAfterOffset</c>: the segment that starts where the segment at <paramref name="offset"/> ends.</summary>
    public static (string Text, int Start, int End) TextAfterOffset(string text, int offset, int boundary, List<int>? lineStarts = null)
    {
        (_, _, int end) = TextAtOffset(text, offset, boundary, lineStarts);
        if (end >= text.Length)
        {
            return (string.Empty, text.Length, text.Length);
        }

        (string segment, int nextStart, int nextEnd) = TextAtOffset(text, end, boundary, lineStarts);
        return nextStart < end ? (Substring(text, end, nextEnd), end, nextEnd) : (segment, nextStart, nextEnd);
    }

    /// <summary>
    ///  <c>GetStringAtOffset</c>: the character, word, sentence, line (without its line feed) or paragraph at
    ///  <paramref name="offset"/>.
    /// </summary>
    public static (string Text, int Start, int End) StringAtOffset(string text, int offset, int granularity, List<int>? lineStarts = null)
    {
        offset = Math.Clamp(offset, 0, text.Length);
        int start;
        int end;
        switch (granularity)
        {
            case GranularityChar:
                return TextAtOffset(text, offset, BoundaryChar);
            case GranularityWord:
            {
                // The word that contains the offset, else the next one (from whitespace or punctuation).
                List<int> starts = WordStarts(text);
                List<int> ends = WordEnds(text);
                start = -1;
                end = -1;
                for (int i = 0; i < starts.Count; i++)
                {
                    if (starts[i] <= offset && offset < ends[i])
                    {
                        (start, end) = (starts[i], ends[i]);
                        break;
                    }

                    if (starts[i] > offset)
                    {
                        (start, end) = (starts[i], ends[i]);
                        break;
                    }
                }

                if (start < 0)
                {
                    return (string.Empty, offset, offset);
                }

                break;
            }

            case GranularitySentence:
                (start, end) = Segment(SentenceStarts(text), offset, text.Length);
                while (end > start && char.IsWhiteSpace(text[end - 1]))
                {
                    end--;
                }

                break;
            case GranularityLine:
            case GranularityParagraph:
                (start, end) = Segment(granularity == GranularityLine && lineStarts is not null ? lineStarts : LogicalLineStarts(text), offset, text.Length);
                if (end > start && text[end - 1] == '\n')
                {
                    end--;
                }

                if (end > start && text[end - 1] == '\r')
                {
                    end--;
                }

                break;
            default:
                return (string.Empty, offset, offset);
        }

        return (Substring(text, start, end), start, end);
    }

    /// <summary>
    ///  The change from <paramref name="before"/> to <paramref name="after"/> as AT-SPI2 text-changed events: the
    ///  deleted text and the inserted text at <c>Start</c> (the common prefix and suffix left out).
    /// </summary>
    public static (int Start, string Deleted, string Inserted) Difference(string before, string after)
    {
        int prefix = 0;
        int max = Math.Min(before.Length, after.Length);
        while (prefix < max && before[prefix] == after[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < max - prefix && before[before.Length - 1 - suffix] == after[after.Length - 1 - suffix])
        {
            suffix++;
        }

        return (prefix, before[prefix..(before.Length - suffix)], after[prefix..(after.Length - suffix)]);
    }
}
