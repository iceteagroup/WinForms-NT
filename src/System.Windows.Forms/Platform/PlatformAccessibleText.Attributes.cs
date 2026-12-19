// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The formatting of a run of text as the screen readers ask for it (UI Automation's text attributes, the attributed
///  strings of NSAccessibility and UIAccessibility, AT-SPI2's text attributes, Android's spans): font, size, weight,
///  italic, underline, strikethrough and colors. A text box has one run in its font and colors; a rich text box one run
///  per character format. Immutable.
/// </summary>
public sealed record PlatformTextAttributes
{
    /// <summary>The font family name.</summary>
    public string FontName { get; init; } = string.Empty;

    /// <summary>The font size in points.</summary>
    public float FontSize { get; init; }

    /// <summary>The font weight (CSS and UI Automation scale: 400 normal, 700 bold).</summary>
    public int FontWeight { get; init; } = 400;

    public bool IsItalic { get; init; }

    public bool IsUnderline { get; init; }

    public bool IsStrikethrough { get; init; }

    /// <summary>The text color (opaque).</summary>
    public Color ForeColor { get; init; }

    /// <summary>The background color (opaque).</summary>
    public Color BackColor { get; init; }

    /// <summary>Hidden text (a rich text box's hidden runs): part of the text, not displayed.</summary>
    public bool IsHidden { get; init; }

    /// <summary>Superscript (1) or subscript (-1) text; 0 on the baseline.</summary>
    public int BaselineShift { get; init; }

    /// <summary>The address of a link (a rich text box hyperlink), or <see langword="null"/>.</summary>
    public string? Link { get; init; }

    public bool IsBold => FontWeight >= 600;

    /// <summary>The attributes of a font and colors (a text box, the default of a rich text box).</summary>
    public static PlatformTextAttributes FromFont(Font font, Color foreColor, Color backColor) => new()
    {
        FontName = font.Name,
        FontSize = font.SizeInPoints,
        FontWeight = font.Bold ? 700 : 400,
        IsItalic = font.Italic,
        IsUnderline = font.Underline,
        IsStrikethrough = font.Strikeout,
        ForeColor = Opaque(foreColor, Color.Black),
        BackColor = Opaque(backColor, Color.White),
    };

    internal static Color Opaque(Color color, Color fallback)
        => color.IsEmpty || color.A == 0 ? Color.FromArgb(255, fallback.R, fallback.G, fallback.B) : Color.FromArgb(255, color.R, color.G, color.B);

    /// <summary>"r,g,b" (AT-SPI2's color attribute values).</summary>
    public static string ToRgbString(Color color) => $"{color.R},{color.G},{color.B}";

    /// <summary>The 0x00BBGGRR value of a color (Win32 COLORREF, UI Automation's color attributes).</summary>
    public static int ToColorRef(Color color) => color.R | color.G << 8 | color.B << 16;
}

/// <summary>A run of text with the same <see cref="PlatformTextAttributes"/> (UTF-16 indexes in <see cref="PlatformAccessibleText.Text"/>).</summary>
public readonly record struct PlatformTextRun(int Start, int Length, PlatformTextAttributes Attributes)
{
    public int End => Start + Length;
}

// The formatting runs and the code point offsets of the text.
public sealed partial class PlatformAccessibleText
{
    private PlatformTextRun[] _runs = [];
    private PlatformTextAttributes? _default;
    private int _hasSurrogates = -1;

    /// <summary>
    ///  The attributes of the text where no run says otherwise (the font and colors of the control): AT-SPI2's default
    ///  attributes, the attributes of an empty text.
    /// </summary>
    public PlatformTextAttributes DefaultAttributes
    {
        get => _default ??= new PlatformTextAttributes();
        init => _default = value;
    }

    /// <summary>
    ///  The formatting runs, in order, without gaps or overlaps (characters not covered by a run have
    ///  <see cref="DefaultAttributes"/>). Empty for a text in one format (a text box): read <see cref="GetRun"/>.
    /// </summary>
    public IReadOnlyList<PlatformTextRun> Runs
    {
        get => _runs;
        init => _runs = Normalize(value, Length);
    }

    /// <summary>Whether the text has more than one format.</summary>
    public bool HasFormatting => _runs.Length > 1 || _runs.Length == 1 && (_runs[0].Length < Length || !_runs[0].Attributes.Equals(DefaultAttributes));

    /// <summary>
    ///  The run that contains the character at <paramref name="index"/> (the last character for the end of the text):
    ///  its attributes and its range. A part of the text without a run is one run of <see cref="DefaultAttributes"/>.
    /// </summary>
    public PlatformTextRun GetRun(int index)
    {
        index = Math.Clamp(index, 0, Math.Max(0, Length - 1));
        PlatformTextRun[] runs = _runs;
        int lo = 0;
        int hi = runs.Length - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) >> 1;
            if (runs[mid].End <= index)
            {
                lo = mid + 1;
            }
            else if (runs[mid].Start > index)
            {
                hi = mid - 1;
            }
            else
            {
                return runs[mid];
            }
        }

        // In a gap: from the end of the run before to the start of the run after.
        int gapStart = hi >= 0 ? runs[hi].End : 0;
        int gapEnd = lo < runs.Length ? runs[lo].Start : Length;
        return new PlatformTextRun(gapStart, Math.Max(0, gapEnd - gapStart), DefaultAttributes);
    }

    /// <summary>The attributes of the character at <paramref name="index"/>.</summary>
    public PlatformTextAttributes GetAttributes(int index) => GetRun(index).Attributes;

    /// <summary>The runs (each clipped to the range) of the characters between <paramref name="start"/> and <paramref name="end"/>; one for an empty range.</summary>
    public IEnumerable<PlatformTextRun> GetRuns(int start, int end)
    {
        start = Math.Clamp(start, 0, Length);
        end = Math.Clamp(end, start, Length);
        if (end <= start)
        {
            PlatformTextRun run = GetRun(start);
            yield return new PlatformTextRun(start, 0, run.Attributes);
            yield break;
        }

        int index = start;
        while (index < end)
        {
            PlatformTextRun run = GetRun(index);
            int runEnd = Math.Max(index + 1, Math.Min(run.End, end));
            yield return new PlatformTextRun(index, runEnd - index, run.Attributes);
            index = runEnd;
        }
    }

    /// <summary>
    ///  The value of an attribute over a range: whether the whole range has the same value (else UI Automation's mixed
    ///  attribute value). An empty range gives the value at its position.
    /// </summary>
    public bool TryGetUniform<T>(int start, int end, Func<PlatformTextAttributes, T> attribute, out T value)
    {
        value = default!;
        bool first = true;
        foreach (PlatformTextRun run in GetRuns(start, end))
        {
            T v = attribute(run.Attributes);
            if (first)
            {
                value = v;
                first = false;
            }
            else if (!EqualityComparer<T>.Default.Equals(v, value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///  The first range (searching forward from <paramref name="start"/>, or backward from <paramref name="end"/>) of
    ///  consecutive characters inside [start, end) whose attribute equals <paramref name="value"/>, or
    ///  <see langword="null"/> (UI Automation's FindAttribute).
    /// </summary>
    public (int Start, int End)? FindAttribute<T>(int start, int end, Func<PlatformTextAttributes, T> attribute, T value, bool backward)
    {
        List<PlatformTextRun> runs = [.. GetRuns(start, end)];
        if (runs.Count == 0 || runs[0].Length == 0)
        {
            return null;
        }

        if (backward)
        {
            runs.Reverse();
        }

        int foundStart = -1;
        int foundEnd = -1;
        foreach (PlatformTextRun run in runs)
        {
            if (EqualityComparer<T>.Default.Equals(attribute(run.Attributes), value))
            {
                if (foundStart < 0)
                {
                    (foundStart, foundEnd) = (run.Start, run.End);
                }
                else
                {
                    foundStart = Math.Min(foundStart, run.Start);
                    foundEnd = Math.Max(foundEnd, run.End);
                }
            }
            else if (foundStart >= 0)
            {
                break;
            }
        }

        return foundStart < 0 ? null : (foundStart, foundEnd);
    }

    private static PlatformTextRun[] Normalize(IReadOnlyList<PlatformTextRun>? runs, int length)
    {
        if (runs is null || runs.Count == 0)
        {
            return [];
        }

        List<PlatformTextRun> result = new(runs.Count);
        int position = 0;
        foreach (PlatformTextRun run in runs)
        {
            int start = Math.Max(position, Math.Clamp(run.Start, 0, length));
            int end = Math.Clamp(run.End, start, length);
            if (end <= start)
            {
                continue;
            }

            if (result.Count > 0 && result[^1].End == start && result[^1].Attributes.Equals(run.Attributes))
            {
                result[^1] = result[^1] with { Length = end - result[^1].Start };
            }
            else
            {
                result.Add(new PlatformTextRun(start, end - start, run.Attributes));
            }

            position = end;
        }

        return [.. result];
    }

    // ---------------------------------------------------------------------------------------------------------
    // Code points (AT-SPI2 counts characters, not UTF-16 code units)
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The position of the caret as a screen reader reads it ("insertion point at line 2, character 5" in a multi-line
    ///  text), in the user interface language.
    /// </summary>
    public string DescribeCaret()
    {
        Globalization.CultureInfo culture = Globalization.CultureInfo.CurrentCulture;
        if (!IsMultiline)
        {
            return string.Format(culture, SR.NTAccInsertionPoint, Caret + 1);
        }

        int line = GetLineOfIndex(Caret);
        return string.Format(culture, SR.NTAccInsertionPointLine, line + 1, Caret - GetLineRange(line).Start + 1);
    }

    /// <summary>Whether the text has characters outside the Basic Multilingual Plane (surrogate pairs).</summary>
    public bool HasSurrogatePairs
    {
        get
        {
            if (_hasSurrogates < 0)
            {
                _hasSurrogates = Text.AsSpan().IndexOfAnyInRange('\uD800', '\uDFFF') >= 0 ? 1 : 0;
            }

            return _hasSurrogates == 1;
        }
    }

    /// <summary>The number of characters in code points (a surrogate pair is one).</summary>
    public int CodePointLength => HasSurrogatePairs ? ToCodePoints(Length) : Length;

    /// <summary>The code point offset of a UTF-16 index (an index inside a surrogate pair counts as the pair's start).</summary>
    public int ToCodePoints(int index)
    {
        index = Math.Clamp(index, 0, Length);
        if (!HasSurrogatePairs)
        {
            return index;
        }

        int count = 0;
        string text = Text;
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

    /// <summary>The UTF-16 index of a code point offset (clamped to the text).</summary>
    public int FromCodePoints(int offset)
    {
        if (offset <= 0)
        {
            return 0;
        }

        if (!HasSurrogatePairs)
        {
            return Math.Min(offset, Length);
        }

        string text = Text;
        int i = 0;
        while (offset > 0 && i < text.Length)
        {
            i += char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
            offset--;
        }

        return i;
    }
}
