// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Imaging;

namespace System.Windows.Forms;

// Bidirectional text (Hebrew, Arabic, mixed with Latin text and numbers) and the right-to-left reading order
// (WS_EX_RTLREADING, RightToLeft.Yes). The plain editor places characters left to right at the sum of their
// advances; a line that needs the Unicode bidirectional algorithm (it contains right-to-left characters, or the
// paragraph direction is right to left) is instead drawn as one string by System.Drawing.Managed, which shapes and
// reorders it, and the caret, the selection and hit testing use the visual position of each character measured with
// MeasureCharacterRanges. The caret moves logically (Left goes back in reading order in a left-to-right box and
// forward in a right-to-left box, as the arrows follow the reading direction).
internal sealed partial class NTTextEditor
{
    private const int MaxBidiCache = 256;
    private const float LayoutWidth = 100_000f;

    [ThreadStatic]
    private static Graphics? t_bidiGraphics;

    private static readonly StringFormat s_ltrFormat = CreateBidiFormat(rightToLeft: false);
    private static readonly StringFormat s_rtlFormat = CreateBidiFormat(rightToLeft: true);

    private readonly Dictionary<string, BidiLine> _bidiCache = [];
    private bool _rightToLeft;

    /// <summary>The visual layout of a line: the box of each character and its direction.</summary>
    private sealed class BidiLine
    {
        public required float Width { get; init; }

        public required float[] Left { get; init; }

        public required float[] Right { get; init; }

        public required bool[] RightToLeft { get; init; }
    }

    /// <summary>The paragraph direction: right to left (WS_EX_RTLREADING, RightToLeft.Yes).</summary>
    internal override bool RightToLeft
    {
        get => _rightToLeft;
        set
        {
            if (_rightToLeft != value)
            {
                _rightToLeft = value;
                _bidiCache.Clear();
                RelayoutAll();
                Invalidate();
            }
        }
    }

    private static StringFormat CreateBidiFormat(bool rightToLeft)
    {
        StringFormat format = (StringFormat)FontMetrics.Format.Clone();
        if (rightToLeft)
        {
            // Laid out in a wide box from its left edge: Far is the left side for a right-to-left paragraph.
            format.FormatFlags |= StringFormatFlags.DirectionRightToLeft;
            format.Alignment = StringAlignment.Far;
        }

        return format;
    }

    private StringFormat BidiFormat => _rightToLeft ? s_rtlFormat : s_ltrFormat;

    /// <summary>Whether a character belongs to a right-to-left script (Hebrew, Arabic, Syriac, Thaana, N'Ko...).</summary>
    internal static bool IsRightToLeftChar(char c)
        => c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿';

    private static bool IsStrongLeftToRight(char c) => char.IsLetter(c) && !IsRightToLeftChar(c);

    /// <summary>Whether a line must be laid out by the bidirectional algorithm.</summary>
    private bool UsesBidi(in Line line)
    {
        if (_passwordChar != '\0' || line.Length == 0)
        {
            return false;
        }

        if (_rightToLeft)
        {
            return true;
        }

        ReadOnlySpan<char> text = _text.AsSpan(line.Start, line.Length);
        foreach (char c in text)
        {
            if (IsRightToLeftChar(c))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The width of a laid out line: measured by the bidirectional layout when it needs it.</summary>
    private Line WithBidiWidth(Line line)
    {
        if (UsesBidi(line))
        {
            line.Width = GetBidiLine(line).Width;
        }

        return line;
    }

    private Graphics BidiGraphics
    {
        get
        {
            if (t_bidiGraphics is null)
            {
                Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
                t_bidiGraphics = Graphics.FromImage(bitmap);
                t_bidiGraphics.PageUnit = GraphicsUnit.Pixel;
            }

            // The hint of the measurement mode (ClearType text keeps the unhinted advances).
            t_bidiGraphics.TextRenderingHint = Metrics.MeasureHint;
            return t_bidiGraphics;
        }
    }

    private BidiLine GetBidiLine(in Line line)
    {
        string text = _text.Substring(line.Start, line.Length);
        if (_bidiCache.TryGetValue(text, out BidiLine? cached))
        {
            return cached;
        }

        if (_bidiCache.Count >= MaxBidiCache)
        {
            _bidiCache.Clear();
        }

        BidiLine layout = MeasureBidiLine(text);
        _bidiCache[text] = layout;
        return layout;
    }

    private BidiLine MeasureBidiLine(string text)
    {
        int length = text.Length;
        float[] left = new float[length];
        float[] right = new float[length];
        Graphics g = BidiGraphics;
        StringFormat format = (StringFormat)BidiFormat.Clone();
        RectangleF layout = new(0, 0, LayoutWidth, LineHeight * 2);

        // MeasureCharacterRanges measures at most 32 ranges per call.
        List<CharacterRange> ranges = new(32);
        List<int> indexes = new(32);
        float width = 0;
        int i = 0;
        while (i < length)
        {
            ranges.Clear();
            indexes.Clear();
            while (i < length && ranges.Count < 32)
            {
                int count = char.IsHighSurrogate(text[i]) && i + 1 < length && char.IsLowSurrogate(text[i + 1]) ? 2 : 1;
                ranges.Add(new CharacterRange(i, count));
                indexes.Add(i);
                i += count;
            }

            format.SetMeasurableCharacterRanges([.. ranges]);
            Region[] regions = g.MeasureCharacterRanges(text, _font, layout, format);
            for (int r = 0; r < regions.Length; r++)
            {
                RectangleF bounds = regions[r].GetBounds(g);
                regions[r].Dispose();
                int index = indexes[r];
                left[index] = bounds.Left;
                right[index] = bounds.Right;
                if (ranges[r].Length == 2)
                {
                    left[index + 1] = right[index + 1] = bounds.Right;
                }

                width = Math.Max(width, bounds.Right);
            }
        }

        // The whole line (trailing spaces and characters MeasureCharacterRanges reports empty).
        width = Math.Max(width, g.MeasureString(text, _font, new SizeF(LayoutWidth, LineHeight * 2), format).Width);
        format.Dispose();

        return new BidiLine { Width = width, Left = left, Right = right, RightToLeft = ResolveDirections(text) };
    }

    /// <summary>
    ///  The direction of each character: strong characters keep theirs, numbers are left to right, neutrals between
    ///  two strong characters (or numbers) of the same direction take it and the others take the paragraph direction
    ///  (the N1/N2 rules of the bidirectional algorithm, enough to place the caret).
    /// </summary>
    private bool[] ResolveDirections(string text)
    {
        bool[] rtl = new bool[text.Length];

        // 1 = RTL, -1 = LTR, 0 = neutral. Numbers are left to right but count as RTL for the neutrals around them
        // (rule N1: "European and Arabic numbers act as if they were R").
        int[] strong = new int[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            strong[i] = IsRightToLeftChar(c) || char.IsDigit(c) ? 1 : IsStrongLeftToRight(c) ? -1 : 0;
        }

        for (int i = 0; i < text.Length; i++)
        {
            if (strong[i] != 0)
            {
                rtl[i] = strong[i] > 0 && !char.IsDigit(text[i]);
                continue;
            }

            int before = 0;
            for (int j = i - 1; j >= 0 && before == 0; j--)
            {
                before = strong[j];
            }

            int after = 0;
            for (int j = i + 1; j < text.Length && after == 0; j++)
            {
                after = strong[j];
            }

            rtl[i] = before != 0 && before == after ? before > 0 : _rightToLeft;
        }

        return rtl;
    }

    /// <summary>The x of the caret before <paramref name="index"/> in a bidirectional line (line coordinates, without alignment).</summary>
    private float BidiX(in Line line, int index)
    {
        BidiLine layout = GetBidiLine(line);
        int i = index - line.Start;
        if (i < line.Length)
        {
            // The leading edge of the character after the caret.
            return layout.RightToLeft[i] ? layout.Right[i] : layout.Left[i];
        }

        // At the end of the line: the trailing edge of the last character.
        int last = line.Length - 1;
        return layout.RightToLeft[last] ? layout.Left[last] : layout.Right[last];
    }

    /// <summary>The caret index nearest to <paramref name="x"/> (line coordinates, without alignment).</summary>
    private int BidiIndexFromX(in Line line, float x)
    {
        BidiLine layout = GetBidiLine(line);
        int best = -1;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < line.Length; i++)
        {
            if (layout.Right[i] <= layout.Left[i])
            {
                continue;
            }

            float distance = x < layout.Left[i] ? layout.Left[i] - x : x >= layout.Right[i] ? x - layout.Right[i] : 0;
            if (distance < bestDistance)
            {
                best = i;
                bestDistance = distance;
                if (distance == 0)
                {
                    break;
                }
            }
        }

        if (best < 0)
        {
            return line.Start;
        }

        // The first half of a character (in its reading direction) puts the caret before it.
        float center = (layout.Left[best] + layout.Right[best]) / 2;
        bool before = layout.RightToLeft[best] ? x >= center : x < center;
        int index = line.Start + best + (before ? 0 : 1);
        if (index < line.ContentEnd && char.IsLowSurrogate(_text[index]))
        {
            index++;
        }

        return index;
    }

    /// <summary>Paints a bidirectional line: the selection boxes, then the text drawn as one shaped and reordered string.</summary>
    private void PaintBidiLine(Graphics g, in Line line, float baseX, int y, int lineHeight, Brush fore, Brush selected, Brush selectionBack, int selStart, int selEnd)
    {
        BidiLine layout = GetBidiLine(line);
        string text = _text.Substring(line.Start, line.Length);
        RectangleF bounds = new(baseX, y, LayoutWidth, lineHeight * 2);
        bool hasSelection = selStart >= 0 && selEnd > selStart && selStart < line.ContentEnd && selEnd > line.Start;
        using Region? selection = hasSelection ? new Region() : null;
        if (selection is not null)
        {
            selection.MakeEmpty();
            int s = Math.Max(selStart, line.Start) - line.Start;
            int e = Math.Min(selEnd, line.ContentEnd) - line.Start;
            for (int i = s; i < e; i++)
            {
                if (layout.Right[i] > layout.Left[i])
                {
                    int left = (int)Math.Round(baseX + layout.Left[i]);
                    int right = (int)Math.Round(baseX + layout.Right[i]);
                    selection.Union(new Rectangle(left, y, Math.Max(1, right - left), lineHeight));
                }
            }

            g.FillRegion(selectionBack, selection);
        }

        if (selection is null)
        {
            g.DrawString(text, _font, fore, bounds, BidiFormat);
            return;
        }

        // The selected characters in the selection colors, the others in the text color.
        Drawing.Drawing2D.GraphicsState state = g.Save();
        g.ExcludeClip(selection);
        g.DrawString(text, _font, fore, bounds, BidiFormat);
        g.Restore(state);
        state = g.Save();
        g.SetClip(selection, Drawing.Drawing2D.CombineMode.Intersect);
        g.DrawString(text, _font, selected, bounds, BidiFormat);
        g.Restore(state);
    }
}
