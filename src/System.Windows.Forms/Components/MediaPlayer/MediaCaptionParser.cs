// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace System.Windows.Forms;

/// <summary>
///  Parses WebVTT and SubRip (SRT) caption files into <see cref="MediaCaptionCue"/>s (docs/MEDIA.md, Captions). Both
///  parsers are lenient, as players are: CR, LF and CRLF line ends, a byte order mark, missing blank lines at the end,
///  hours left out, a comma or a dot before the milliseconds, cues whose end is before their start (dropped), and
///  unknown tags (removed) are accepted.
/// </summary>
public static class MediaCaptionParser
{
    /// <summary>Parses caption text in <paramref name="format"/> (<see cref="MediaCaptionFormat.Auto"/>: WebVTT when it starts with "WEBVTT").</summary>
    public static IReadOnlyList<MediaCaptionCue> Parse(string text, MediaCaptionFormat format = MediaCaptionFormat.Auto)
    {
        ArgumentNullException.ThrowIfNull(text);
        text = text.TrimStart('﻿');
        if (format == MediaCaptionFormat.Auto)
        {
            format = text.StartsWith("WEBVTT", StringComparison.Ordinal) ? MediaCaptionFormat.WebVtt : MediaCaptionFormat.SubRip;
        }

        return format == MediaCaptionFormat.WebVtt ? ParseWebVtt(text) : ParseSubRip(text);
    }

    /// <summary>Parses caption bytes (the encoding is detected: a byte order mark, else UTF-8, else Latin-1).</summary>
    public static IReadOnlyList<MediaCaptionCue> Parse(byte[] data, MediaCaptionFormat format = MediaCaptionFormat.Auto)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Parse(MediaCaptionText.Decode(data), format);
    }

    /// <summary>The format of a caption file by its extension (.vtt, .srt), or <see cref="MediaCaptionFormat.Auto"/>.</summary>
    internal static MediaCaptionFormat FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".vtt" or ".webvtt" => MediaCaptionFormat.WebVtt,
        ".srt" => MediaCaptionFormat.SubRip,
        _ => MediaCaptionFormat.Auto,
    };

    private static string[] SplitLines(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    // -------------------------------------------------------------------------------------------------------------
    // WebVTT
    // -------------------------------------------------------------------------------------------------------------

    private static List<MediaCaptionCue> ParseWebVtt(string text)
    {
        string[] lines = SplitLines(text);
        var cues = new List<MediaCaptionCue>();
        int i = 0;

        // The signature line ("WEBVTT", optionally followed by a space or a tab and text), then the header up to the
        // first blank line.
        if (i < lines.Length && lines[i].StartsWith("WEBVTT", StringComparison.Ordinal))
        {
            i++;
        }

        while (i < lines.Length && lines[i].Length > 0)
        {
            i++;
        }

        while (i < lines.Length)
        {
            // Blank lines between blocks.
            while (i < lines.Length && lines[i].Trim().Length == 0)
            {
                i++;
            }

            if (i >= lines.Length)
            {
                break;
            }

            int blockStart = i;
            string first = lines[i];
            if (!first.Contains("-->", StringComparison.Ordinal) && (IsKeyword(first, "NOTE") || IsKeyword(first, "STYLE") || IsKeyword(first, "REGION")))
            {
                // A comment, style or region block: skipped.
                while (i < lines.Length && lines[i].Length > 0)
                {
                    i++;
                }

                continue;
            }

            string? id = null;
            if (!first.Contains("-->", StringComparison.Ordinal))
            {
                id = first.Trim();
                i++;
                if (i >= lines.Length || !lines[i].Contains("-->", StringComparison.Ordinal))
                {
                    // Not a cue: skip the block.
                    while (i < lines.Length && lines[i].Length > 0)
                    {
                        i++;
                    }

                    continue;
                }
            }

            string timing = lines[i++];
            var payload = new StringBuilder();
            while (i < lines.Length && lines[i].Length > 0 && !lines[i].Contains("-->", StringComparison.Ordinal))
            {
                if (payload.Length > 0)
                {
                    payload.Append('\n');
                }

                payload.Append(lines[i]);
                i++;
            }

            if (ParseTimingLine(timing, out TimeSpan start, out TimeSpan end, out string settings) && end > start)
            {
                cues.Add(CreateVttCue(id, start, end, settings, payload.ToString()));
            }

            if (i == blockStart)
            {
                i++;
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }

    private static bool IsKeyword(string line, string keyword) =>
        line.StartsWith(keyword, StringComparison.Ordinal) && (line.Length == keyword.Length || char.IsWhiteSpace(line[keyword.Length]));

    private static MediaCaptionCue CreateVttCue(string? id, TimeSpan start, TimeSpan end, string settings, string payload)
    {
        double? line = null;
        bool linePercent = false;
        MediaCaptionLineAlignment lineAlign = MediaCaptionLineAlignment.Start;
        double? position = null;
        double size = 100;
        MediaCaptionAlignment align = MediaCaptionAlignment.Center;
        MediaCaptionWritingDirection vertical = MediaCaptionWritingDirection.Horizontal;
        string? region = null;
        foreach (string setting in settings.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = setting.IndexOf(':');
            if (colon <= 0 || colon == setting.Length - 1)
            {
                continue;
            }

            string name = setting[..colon], value = setting[(colon + 1)..];
            switch (name)
            {
                case "vertical":
                    vertical = value switch
                    {
                        "rl" => MediaCaptionWritingDirection.VerticalRightToLeft,
                        "lr" => MediaCaptionWritingDirection.VerticalLeftToRight,
                        _ => vertical,
                    };
                    break;
                case "line":
                {
                    string[] parts = value.Split(',');
                    string number = parts[0];
                    if (number.EndsWith('%') && TryPercent(number, out double percent))
                    {
                        line = percent;
                        linePercent = true;
                    }
                    else if (double.TryParse(number, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double n))
                    {
                        line = n;
                        linePercent = false;
                    }

                    if (parts.Length > 1)
                    {
                        lineAlign = parts[1] switch
                        {
                            "center" or "middle" => MediaCaptionLineAlignment.Center,
                            "end" => MediaCaptionLineAlignment.End,
                            _ => MediaCaptionLineAlignment.Start,
                        };
                    }

                    break;
                }

                case "position":
                {
                    string number = value.Split(',')[0];
                    if (TryPercent(number, out double percent))
                    {
                        position = percent;
                    }

                    break;
                }

                case "size":
                    if (TryPercent(value, out double s))
                    {
                        size = s;
                    }

                    break;
                case "align":
                    align = value switch
                    {
                        "start" => MediaCaptionAlignment.Start,
                        "end" => MediaCaptionAlignment.End,
                        "left" => MediaCaptionAlignment.Left,
                        "right" => MediaCaptionAlignment.Right,
                        "center" or "middle" => MediaCaptionAlignment.Center,
                        _ => align,
                    };
                    break;
                case "region":
                    region = value;
                    break;
            }
        }

        return new MediaCaptionCue(start, end, payload)
        {
            Id = id,
            Line = line,
            LineIsPercent = linePercent,
            LineAlignment = lineAlign,
            Position = position,
            Size = size,
            Alignment = align,
            WritingDirection = vertical,
            Region = region,
        };
    }

    private static bool TryPercent(string text, out double value)
    {
        value = 0;
        return text.EndsWith('%')
            && double.TryParse(text.AsSpan(0, text.Length - 1), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value)
            && value is >= 0 and <= 100;
    }

    // -------------------------------------------------------------------------------------------------------------
    // SubRip
    // -------------------------------------------------------------------------------------------------------------

    private static List<MediaCaptionCue> ParseSubRip(string text)
    {
        string[] lines = SplitLines(text);
        var cues = new List<MediaCaptionCue>();
        int i = 0;
        while (i < lines.Length)
        {
            while (i < lines.Length && lines[i].Trim().Length == 0)
            {
                i++;
            }

            if (i >= lines.Length)
            {
                break;
            }

            // The cue number (optional: some files leave it out), then the timing line.
            string? id = null;
            if (!lines[i].Contains("-->", StringComparison.Ordinal))
            {
                id = lines[i].Trim();
                i++;
                if (i >= lines.Length || !lines[i].Contains("-->", StringComparison.Ordinal))
                {
                    continue;
                }
            }

            string timing = lines[i++];
            var payload = new StringBuilder();

            // The text runs to a blank line, or to the next "number / timing" pair (files without blank lines).
            while (i < lines.Length && lines[i].Trim().Length > 0
                && !lines[i].Contains("-->", StringComparison.Ordinal)
                && !(IsCueNumber(lines[i]) && i + 1 < lines.Length && lines[i + 1].Contains("-->", StringComparison.Ordinal)))
            {
                if (payload.Length > 0)
                {
                    payload.Append('\n');
                }

                payload.Append(lines[i]);
                i++;
            }

            if (ParseTimingLine(timing, out TimeSpan start, out TimeSpan end, out _) && end > start)
            {
                cues.Add(CreateSrtCue(id, start, end, payload.ToString()));
            }
        }

        cues.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        return cues;
    }

    private static bool IsCueNumber(string line)
    {
        line = line.Trim();
        if (line.Length == 0)
        {
            return false;
        }

        foreach (char c in line)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static MediaCaptionCue CreateSrtCue(string? id, TimeSpan start, TimeSpan end, string payload)
    {
        // An ASS override tag {\anN} (numeric keypad positions) places the cue; other {\...} tags are removed.
        double? line = null;
        MediaCaptionLineAlignment lineAlign = MediaCaptionLineAlignment.Start;
        MediaCaptionAlignment align = MediaCaptionAlignment.Center;
        int an = payload.IndexOf("{\\an", StringComparison.Ordinal);
        if (an >= 0 && an + 4 < payload.Length && char.IsAsciiDigit(payload[an + 4]))
        {
            int n = payload[an + 4] - '0';
            if (n is >= 7 and <= 9)
            {
                line = 0;
            }
            else if (n is >= 4 and <= 6)
            {
                line = 50;
                lineAlign = MediaCaptionLineAlignment.Center;
            }

            align = (n % 3) switch
            {
                1 => MediaCaptionAlignment.Left,
                0 => MediaCaptionAlignment.Right,
                _ => MediaCaptionAlignment.Center,
            };
        }

        var clean = new StringBuilder(payload.Length);
        for (int k = 0; k < payload.Length; k++)
        {
            if (payload[k] == '{' && k + 1 < payload.Length && payload[k + 1] == '\\')
            {
                int close = payload.IndexOf('}', k);
                if (close > 0)
                {
                    k = close;
                    continue;
                }
            }

            clean.Append(payload[k]);
        }

        return new MediaCaptionCue(start, end, clean.ToString())
        {
            Id = id,
            Line = line,
            LineIsPercent = line is not null,
            LineAlignment = lineAlign,
            Alignment = align,
        };
    }

    // -------------------------------------------------------------------------------------------------------------
    // Timing
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>Parses "start --> end [settings]".</summary>
    internal static bool ParseTimingLine(string line, out TimeSpan start, out TimeSpan end, out string settings)
    {
        start = end = TimeSpan.Zero;
        settings = string.Empty;
        int arrow = line.IndexOf("-->", StringComparison.Ordinal);
        if (arrow < 0)
        {
            return false;
        }

        string left = line[..arrow].Trim();
        string right = line[(arrow + 3)..].Trim();
        int space = right.IndexOfAny([' ', '\t']);
        string endText = space < 0 ? right : right[..space];
        settings = space < 0 ? string.Empty : right[(space + 1)..].Trim();
        return TryParseTimestamp(left, out start) && TryParseTimestamp(endText, out end);
    }

    /// <summary>Parses "hh:mm:ss.ttt", "mm:ss.ttt" (a comma is accepted for the dot; fewer digits of milliseconds too).</summary>
    internal static bool TryParseTimestamp(string text, out TimeSpan time)
    {
        time = TimeSpan.Zero;
        text = text.Trim();
        if (text.Length == 0)
        {
            return false;
        }

        string[] parts = text.Split(':');
        if (parts.Length is < 2 or > 3)
        {
            return false;
        }

        long hours = 0;
        int p = 0;
        if (parts.Length == 3)
        {
            if (!long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out hours))
            {
                return false;
            }

            p = 1;
        }

        if (!int.TryParse(parts[p], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes > 59)
        {
            return false;
        }

        string secondsText = parts[p + 1].Replace(',', '.');
        int dot = secondsText.IndexOf('.');
        string whole = dot < 0 ? secondsText : secondsText[..dot];
        string fraction = dot < 0 ? string.Empty : secondsText[(dot + 1)..];
        if (!int.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out int seconds) || seconds > 59)
        {
            return false;
        }

        int milliseconds = 0;
        if (fraction.Length > 0)
        {
            if (fraction.Length > 3)
            {
                fraction = fraction[..3];
            }

            if (!int.TryParse(fraction.PadRight(3, '0'), NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds))
            {
                return false;
            }
        }

        time = new TimeSpan(0, 0, 0, 0, milliseconds) + TimeSpan.FromSeconds(seconds) + TimeSpan.FromMinutes(minutes) + TimeSpan.FromHours(hours);
        return true;
    }

    // -------------------------------------------------------------------------------------------------------------
    // Markup
    // -------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///  The styled runs of cue markup: <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c> (nested), line breaks as
    ///  "\n" runs; other tags (<c>&lt;v&gt;</c>, <c>&lt;c&gt;</c>, <c>&lt;lang&gt;</c>, <c>&lt;ruby&gt;</c>, timestamps,
    ///  <c>&lt;font&gt;</c>) are removed and the entities decoded.
    /// </summary>
    internal static IReadOnlyList<MediaCaptionRun> ParseMarkup(string markup)
    {
        var runs = new List<MediaCaptionRun>();
        int bold = 0, italic = 0, underline = 0;
        var text = new StringBuilder();

        void Flush()
        {
            if (text.Length > 0)
            {
                runs.Add(new MediaCaptionRun(text.ToString(), bold > 0, italic > 0, underline > 0));
                text.Clear();
            }
        }

        for (int i = 0; i < markup.Length; i++)
        {
            char c = markup[i];
            if (c == '<')
            {
                int close = markup.IndexOf('>', i + 1);
                if (close < 0)
                {
                    // A lone "<": text.
                    text.Append(c);
                    continue;
                }

                string tag = markup.Substring(i + 1, close - i - 1).Trim();
                bool end = tag.StartsWith('/');
                string name = (end ? tag[1..] : tag).Split([' ', '.', '\t'], 2)[0].ToLowerInvariant();
                int delta = end ? -1 : 1;
                switch (name)
                {
                    case "b":
                        Flush();
                        bold = Math.Max(0, bold + delta);
                        break;
                    case "i":
                        Flush();
                        italic = Math.Max(0, italic + delta);
                        break;
                    case "u":
                        Flush();
                        underline = Math.Max(0, underline + delta);
                        break;
                    case "rt" when !end:
                        // Ruby text: left out (shown as the base text only).
                        int rtEnd = markup.IndexOf("</rt>", close, StringComparison.OrdinalIgnoreCase);
                        if (rtEnd > 0)
                        {
                            close = rtEnd + 4;
                        }

                        break;
                }

                i = close;
                continue;
            }

            if (c == '&')
            {
                int semi = markup.IndexOf(';', i + 1);
                if (semi > i && semi - i <= 10 && DecodeEntity(markup.AsSpan(i + 1, semi - i - 1)) is { } decoded)
                {
                    text.Append(decoded);
                    i = semi;
                    continue;
                }
            }

            if (c == '\n')
            {
                Flush();
                runs.Add(new MediaCaptionRun("\n", false, false, false));
                continue;
            }

            text.Append(c);
        }

        Flush();
        return runs;
    }

    private static string? DecodeEntity(ReadOnlySpan<char> name)
    {
        switch (name)
        {
            case "amp": return "&";
            case "lt": return "<";
            case "gt": return ">";
            case "nbsp": return " ";
            case "lrm": return "‎";
            case "rlm": return "‏";
            case "quot": return "\"";
            case "apos": return "'";
        }

        if (name.Length > 1 && name[0] == '#')
        {
            bool hex = name.Length > 2 && (name[1] == 'x' || name[1] == 'X');
            if (int.TryParse(name[(hex ? 2 : 1)..], hex ? NumberStyles.HexNumber : NumberStyles.None, CultureInfo.InvariantCulture, out int code)
                && code is > 0 and <= 0x10FFFF and not (>= 0xD800 and <= 0xDFFF))
            {
                return char.ConvertFromUtf32(code);
            }
        }

        return null;
    }

    /// <summary>The plain text of runs.</summary>
    internal static string PlainText(IReadOnlyList<MediaCaptionRun> runs)
    {
        var text = new StringBuilder();
        foreach (MediaCaptionRun run in runs)
        {
            text.Append(run.Text);
        }

        return text.ToString();
    }
}
