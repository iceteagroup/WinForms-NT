// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;

namespace System.Windows.Forms.Platform;

/// <summary>
///  The text units a screen reader moves by. The values are those of UI Automation's TextUnit (a unit a text does not
///  have falls back to the next larger one: <see cref="Format"/> is read as <see cref="Word"/>, <see cref="Page"/> as
///  <see cref="Document"/>).
/// </summary>
public enum PlatformTextUnit
{
    Character = 0,
    Format = 1,
    Word = 2,
    Line = 3,
    Paragraph = 4,
    Page = 5,
    Document = 6,
}

/// <summary>
///  The text of a text element (a text box, a masked text box, a rich text box, the edit field of a combo box or of an
///  up-down) as a screen reader moves through it: the characters, the caret and the selection, the visual lines (after
///  word wrap) and the visible part, as they were when the snapshot was built (<see cref="PlatformAccessibleNode.Text"/>).
///  Immutable: safe to read from any thread. The bounds of a range are asked from the UI thread
///  (<see cref="PlatformAccessibilityTree.GetTextBounds"/>).
/// </summary>
/// <remarks>
///  The indexes are UTF-16 positions in <see cref="Text"/>, the same as those of <see cref="TextBoxBase.SelectionStart"/>.
///  A password box gives as many bullets as it has characters (the positions without the characters). Word, line and
///  paragraph boundaries are computed here (<see cref="NextBoundary"/>, <see cref="GetUnitRange"/>, <see cref="NextSegment"/>),
///  so that every bridge moves by the same units.
/// </remarks>
public sealed partial class PlatformAccessibleText
{
    private readonly int[] _lineStarts;

    public PlatformAccessibleText(string text, int selectionStart, int selectionLength, int caret, IReadOnlyList<int>? lineStarts = null,
        bool multiline = false, (int Start, int Length)? visibleRange = null, bool isPassword = false, bool isReadOnly = false)
    {
        Text = text ?? string.Empty;
        int length = Text.Length;
        SelectionStart = Math.Clamp(selectionStart, 0, length);
        SelectionLength = Math.Clamp(selectionLength, 0, length - SelectionStart);
        Caret = Math.Clamp(caret, 0, length);
        IsMultiline = multiline;
        IsPassword = isPassword;
        IsReadOnly = isReadOnly;

        // Line starts: increasing, the first one 0 (a text without lines is one line).
        List<int> starts = [0];
        if (lineStarts is not null)
        {
            foreach (int start in lineStarts)
            {
                if (start > starts[^1] && start <= length)
                {
                    starts.Add(start);
                }
            }
        }

        _lineStarts = [.. starts];
        (int Start, int Length) visible = visibleRange ?? (0, length);
        int visibleStart = Math.Clamp(visible.Start, 0, length);
        VisibleRange = (visibleStart, Math.Clamp(visible.Length, 0, length - visibleStart));
    }

    /// <summary>The characters (bullets for a password box).</summary>
    public string Text { get; }

    public int Length => Text.Length;

    /// <summary>The start of the selection (the caret position when <see cref="SelectionLength"/> is 0).</summary>
    public int SelectionStart { get; }

    public int SelectionLength { get; }

    public int SelectionEnd => SelectionStart + SelectionLength;

    /// <summary>The insertion point: the active end of the selection.</summary>
    public int Caret { get; }

    public bool IsMultiline { get; }

    public bool IsPassword { get; }

    public bool IsReadOnly { get; }

    /// <summary>The characters shown in the view (the lines that are scrolled into view).</summary>
    public (int Start, int Length) VisibleRange { get; }

    /// <summary>The first character of each visual line (after word wrap).</summary>
    public IReadOnlyList<int> LineStarts => _lineStarts;

    public int LineCount => _lineStarts.Length;

    /// <summary>The visual line of a character (the last line for the end of the text).</summary>
    public int GetLineOfIndex(int index)
    {
        index = Math.Clamp(index, 0, Length);
        int line = Array.BinarySearch(_lineStarts, index);
        return line >= 0 ? line : Math.Max(0, ~line - 1);
    }

    /// <summary>The characters of a visual line, its line break included.</summary>
    public (int Start, int Length) GetLineRange(int line)
    {
        if (line < 0 || line >= _lineStarts.Length)
        {
            return (Math.Clamp(line < 0 ? 0 : Length, 0, Length), 0);
        }

        int start = _lineStarts[line];
        int end = line + 1 < _lineStarts.Length ? _lineStarts[line + 1] : Length;
        return (start, end - start);
    }

    /// <summary>The end of the content of a visual line: before its line break.</summary>
    public int GetLineContentEnd(int line)
    {
        (int start, int length) = GetLineRange(line);
        int end = start + length;
        while (end > start && Text[end - 1] is '\n' or '\r' or '\u2028' or '\u2029')
        {
            end--;
        }

        return end;
    }

    /// <summary>The substring of a range (clamped to the text).</summary>
    public string GetText(int start, int length)
    {
        start = Math.Clamp(start, 0, Length);
        length = Math.Clamp(length, 0, Length - start);
        return Text.Substring(start, length);
    }

    // ---------------------------------------------------------------------------------------------------------
    // Units
    // ---------------------------------------------------------------------------------------------------------

    /// <summary>The unit the text moves by for <paramref name="unit"/> (Format is read as Word, Page as Document).</summary>
    public static PlatformTextUnit Effective(PlatformTextUnit unit) => unit switch
    {
        PlatformTextUnit.Format => PlatformTextUnit.Word,
        PlatformTextUnit.Page => PlatformTextUnit.Document,
        _ => unit,
    };

    /// <summary>Whether a unit starts at <paramref name="index"/> (the start and the end of the text are boundaries of every unit).</summary>
    public bool IsBoundary(int index, PlatformTextUnit unit)
    {
        if (index <= 0 || index >= Length)
        {
            return true;
        }

        switch (Effective(unit))
        {
            case PlatformTextUnit.Character:
                // Not inside a surrogate pair or a CR LF.
                return !(char.IsLowSurrogate(Text[index]) && char.IsHighSurrogate(Text[index - 1]))
                    && !(Text[index] == '\n' && Text[index - 1] == '\r');
            case PlatformTextUnit.Word:
                CharClass current = ClassOf(index);
                CharClass previous = ClassOf(index - 1);
                if (current == CharClass.LineBreak)
                {
                    return previous != CharClass.LineBreak || (Text[index] == '\n' && Text[index - 1] != '\r');
                }

                return current != CharClass.Space && (current != previous || current == CharClass.Punctuation && Text[index] != Text[index - 1]);
            case PlatformTextUnit.Line:
                return Array.BinarySearch(_lineStarts, index) >= 0;
            case PlatformTextUnit.Paragraph:
                char before = Text[index - 1];
                return before is '\n' or '\u2029' || (before == '\r' && Text[index] != '\n');
            default:
                return false;
        }
    }

    /// <summary>The first boundary of <paramref name="unit"/> after <paramref name="index"/> (the length of the text when there is none).</summary>
    public int NextBoundary(int index, PlatformTextUnit unit)
    {
        if (index >= Length)
        {
            return Length;
        }

        if (Effective(unit) == PlatformTextUnit.Line)
        {
            int line = GetLineOfIndex(Math.Max(0, index));
            return line + 1 < _lineStarts.Length ? _lineStarts[line + 1] : Length;
        }

        int i = Math.Max(0, index) + 1;
        while (i < Length && !IsBoundary(i, unit))
        {
            i++;
        }

        return i;
    }

    /// <summary>The last boundary of <paramref name="unit"/> before <paramref name="index"/> (0 when there is none).</summary>
    public int PreviousBoundary(int index, PlatformTextUnit unit)
    {
        if (index <= 0)
        {
            return 0;
        }

        index = Math.Min(index, Length);
        if (Effective(unit) == PlatformTextUnit.Line)
        {
            int line = GetLineOfIndex(index - 1);
            return _lineStarts[line];
        }

        int i = index - 1;
        while (i > 0 && !IsBoundary(i, unit))
        {
            i--;
        }

        return i;
    }

    /// <summary>
    ///  The unit that contains <paramref name="index"/> (UI Automation's ExpandToEnclosingUnit): from the boundary at or
    ///  before it to the next boundary. A word includes the spaces after it, a line and a paragraph their line break.
    /// </summary>
    public (int Start, int End) GetUnitRange(int index, PlatformTextUnit unit)
    {
        index = Math.Clamp(index, 0, Length);
        if (Effective(unit) == PlatformTextUnit.Document)
        {
            return (0, Length);
        }

        int start = index < Length && IsBoundary(index, unit) ? index : PreviousBoundary(index, unit);
        if (index == Length && Length > 0)
        {
            start = PreviousBoundary(Length, unit);
        }

        return (start, NextBoundary(start, unit));
    }

    /// <summary>
    ///  Moves <paramref name="index"/> by <paramref name="count"/> units (negative: backward), from boundary to boundary.
    ///  Returns the new index; <paramref name="moved"/> is the number of units actually moved.
    /// </summary>
    public int Move(int index, PlatformTextUnit unit, int count, out int moved)
    {
        moved = 0;
        index = Math.Clamp(index, 0, Length);
        if (Effective(unit) == PlatformTextUnit.Document)
        {
            if (count > 0 && index < Length)
            {
                moved = 1;
                return Length;
            }

            if (count < 0 && index > 0)
            {
                moved = -1;
                return 0;
            }

            return index;
        }

        while (count > 0 && index < Length)
        {
            index = NextBoundary(index, unit);
            moved++;
            count--;
        }

        while (count < 0 && index > 0)
        {
            index = PreviousBoundary(index, unit);
            moved--;
            count++;
        }

        return index;
    }

    /// <summary>
    ///  The segment a screen reader reads when it moves forward from <paramref name="index"/> by <paramref name="unit"/>
    ///  (Android's text traversal at a movement granularity): the next character, the next word (without the spaces
    ///  around it), the rest of the line or the next line, the next paragraph (without its line break); <see langword="null"/>
    ///  at the end of the text.
    /// </summary>
    public (int Start, int End)? NextSegment(int index, PlatformTextUnit unit)
    {
        index = Math.Clamp(index, 0, Length);
        if (index >= Length)
        {
            return null;
        }

        switch (Effective(unit))
        {
            case PlatformTextUnit.Character:
                return (index, NextBoundary(index, PlatformTextUnit.Character));
            case PlatformTextUnit.Word:
                // (Inside a word: the rest of it.)
                int start = index;
                while (start < Length && ClassOf(start) is CharClass.Space or CharClass.LineBreak)
                {
                    start++;
                }

                if (start >= Length)
                {
                    return null;
                }

                return (start, WordEnd(start));
            case PlatformTextUnit.Line:
                int line = GetLineOfIndex(index);
                int end = GetLineContentEnd(line);
                if (index >= end)
                {
                    // At the end of a line's content: the next line.
                    if (line + 1 >= LineCount)
                    {
                        return null;
                    }

                    line++;
                    index = GetLineRange(line).Start;
                    end = GetLineContentEnd(line);
                }

                return (index, Math.Max(index, end));
            case PlatformTextUnit.Paragraph:
                int p = index;
                while (p < Length && Text[p] is '\n' or '\r' or '\u2029')
                {
                    p++;
                }

                if (p >= Length)
                {
                    return null;
                }

                int pEnd = NextBoundary(p, PlatformTextUnit.Paragraph);
                while (pEnd > p && Text[pEnd - 1] is '\n' or '\r' or '\u2029')
                {
                    pEnd--;
                }

                return (p, pEnd);
            default:
                return (index, Length);
        }
    }

    /// <summary>The segment read when moving backward from <paramref name="index"/> (see <see cref="NextSegment"/>); <see langword="null"/> at the start.</summary>
    public (int Start, int End)? PreviousSegment(int index, PlatformTextUnit unit)
    {
        index = Math.Clamp(index, 0, Length);
        if (index <= 0)
        {
            return null;
        }

        switch (Effective(unit))
        {
            case PlatformTextUnit.Character:
                return (PreviousBoundary(index, PlatformTextUnit.Character), index);
            case PlatformTextUnit.Word:
                int end = index;
                while (end > 0 && ClassOf(end - 1) is CharClass.Space or CharClass.LineBreak)
                {
                    end--;
                }

                if (end <= 0)
                {
                    return null;
                }

                int start = end - 1;
                while (start > 0 && !IsBoundary(start, PlatformTextUnit.Word))
                {
                    start--;
                }

                return (start, end);
            case PlatformTextUnit.Line:
                int line = GetLineOfIndex(index);
                int lineStart = GetLineRange(line).Start;
                if (index <= lineStart || index == Length && lineStart == Length)
                {
                    if (line == 0)
                    {
                        return null;
                    }

                    line = GetLineOfIndex(index - 1);
                    return (GetLineRange(line).Start, GetLineContentEnd(line));
                }

                return (lineStart, Math.Min(index, GetLineContentEnd(line)) is int e && e > lineStart ? e : index);
            case PlatformTextUnit.Paragraph:
                int pEnd = index;
                while (pEnd > 0 && Text[pEnd - 1] is '\n' or '\r' or '\u2029')
                {
                    pEnd--;
                }

                if (pEnd <= 0)
                {
                    return null;
                }

                return (PreviousBoundary(pEnd, PlatformTextUnit.Paragraph), pEnd);
            default:
                return (0, index);
        }
    }

    private int WordEnd(int start)
    {
        int end = start + 1;
        while (end < Length && !IsBoundary(end, PlatformTextUnit.Word) && ClassOf(end) is not (CharClass.Space or CharClass.LineBreak))
        {
            end++;
        }

        return end;
    }

    private enum CharClass
    {
        Space,
        LineBreak,
        Word,
        Punctuation,
    }

    private CharClass ClassOf(int index)
    {
        char c = Text[index];
        if (c is '\n' or '\r' or '\u2028' or '\u2029')
        {
            return CharClass.LineBreak;
        }

        if (char.IsWhiteSpace(c))
        {
            return CharClass.Space;
        }

        if (IsPassword)
        {
            return CharClass.Word;
        }

        if (char.IsLetterOrDigit(c) || char.IsSurrogate(c) || c == '_')
        {
            return CharClass.Word;
        }

        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(c);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark
            or UnicodeCategory.ConnectorPunctuation)
        {
            return CharClass.Word;
        }

        // An apostrophe or a hyphen between two letters is part of the word ("don't", "e-mail").
        if (c is '\'' or '’' or '-' && index > 0 && index + 1 < Text.Length && char.IsLetter(Text[index - 1]) && char.IsLetter(Text[index + 1]))
        {
            return CharClass.Word;
        }

        return CharClass.Punctuation;
    }

    public override string ToString() => $"\"{Text}\" [{SelectionStart}, {SelectionLength}] caret {Caret}, {LineCount} lines";
}
