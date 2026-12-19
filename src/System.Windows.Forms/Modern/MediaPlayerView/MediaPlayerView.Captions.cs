// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace System.Windows.Forms;

/// <summary>Caption rendering of <see cref="MediaPlayerView"/> (docs/MEDIA.md, Captions).</summary>
public partial class MediaPlayerView
{
    private float _captionScale = 1f;
    private Font? _captionFont;
    private Color _captionForeColor = Color.Empty;
    private Color _captionBackColor = Color.Empty;

    /// <summary>
    ///  Gets or sets the size of the captions relative to the default (1: a line is about 1/19 of the video height,
    ///  as on the platforms' players). From 0.25 to 4.
    /// </summary>
    [Category("Appearance"), DefaultValue(1f), Description("The size of the captions relative to the default.")]
    public float CaptionScale
    {
        get => _captionScale;
        set
        {
            if (float.IsNaN(value) || value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The scale must be above zero.");
            }

            _captionScale = Math.Clamp(value, 0.25f, 4f);
            Invalidate();
        }
    }

    /// <summary>Gets or sets the font family and style of the captions (its size is ignored: see <see cref="CaptionScale"/>); <see langword="null"/> uses the view's font family.</summary>
    [Category("Appearance"), DefaultValue(null), Description("The font of the captions (the size follows the video).")]
    public Font? CaptionFont
    {
        get => _captionFont;
        set
        {
            _captionFont = value;
            Invalidate();
        }
    }

    /// <summary>Gets or sets the color of the caption text; <see cref="Color.Empty"/> uses the theme's (<c>MediaPlayerView.CaptionFore</c>, white).</summary>
    [Category("Appearance"), Description("The color of the caption text (empty: the theme's).")]
    public Color CaptionForeColor
    {
        get => _captionForeColor;
        set
        {
            _captionForeColor = value;
            Invalidate();
        }
    }

    private bool ShouldSerializeCaptionForeColor() => !_captionForeColor.IsEmpty;

    private void ResetCaptionForeColor() => CaptionForeColor = Color.Empty;

    /// <summary>
    ///  Gets or sets the color of the box behind each caption line; <see cref="Color.Empty"/> uses the theme's
    ///  (<c>MediaPlayerView.CaptionBack</c>, black at 75 %), <see cref="Color.Transparent"/> draws no box.
    /// </summary>
    [Category("Appearance"), Description("The color of the box behind the captions (empty: the theme's).")]
    public Color CaptionBackColor
    {
        get => _captionBackColor;
        set
        {
            _captionBackColor = value;
            Invalidate();
        }
    }

    private bool ShouldSerializeCaptionBackColor() => !_captionBackColor.IsEmpty;

    private void ResetCaptionBackColor() => CaptionBackColor = Color.Empty;

    /// <summary>The caption text color in use.</summary>
    internal Color EffectiveCaptionForeColor => _captionForeColor.IsEmpty ? ModernTheme.Get("MediaPlayerView.CaptionFore", "#FFFFFF", "#FFFFFF") : _captionForeColor;

    /// <summary>The caption box color in use.</summary>
    internal Color EffectiveCaptionBackColor => _captionBackColor.IsEmpty ? ModernTheme.Get("MediaPlayerView.CaptionBack", "#BF000000", "#BF000000") : _captionBackColor;

    /// <summary>The caption lines drawn by the last paint (tests): their boxes in client coordinates and their text.</summary>
    internal List<(Rectangle Box, string Text)> NTCaptionLines { get; } = new();

    private void OnPlayerCaptionsChanged(object? sender, EventArgs e) => Invalidate();

    private void OnPlayerTracksChanged(object? sender, EventArgs e)
    {
        _bar.OnPlayerChanged();
        Invalidate();
    }

    /// <summary>The pixel height of a caption line in an area of the given height.</summary>
    internal int CaptionLineHeight(int areaHeight) => Math.Max(LogicalToDeviceUnits(10), (int)Math.Round(areaHeight / 19.0 * _captionScale));

    /// <summary>Draws the current captions in <paramref name="area"/> (the video, above the transport bar when it shows).</summary>
    private void PaintCaptions(Graphics g, Rectangle area, int referenceHeight)
    {
        NTCaptionLines.Clear();
        IReadOnlyList<MediaCaptionCue> cues = _player.CurrentCaptions;
        if (cues.Count == 0 || _player.SelectedCaptionTrack is not { } track || !MediaPlayer.IsVisibleKind(track) || area.Width < 20 || area.Height < 20)
        {
            return;
        }

        int lineHeight = CaptionLineHeight(Math.Max(area.Height, referenceHeight));
        float emPixels = lineHeight / 1.25f;
        FontFamily family = (_captionFont ?? Font).FontFamily;
        FontStyle baseStyle = _captionFont?.Style ?? FontStyle.Regular;
        Color fore = EffectiveCaptionForeColor;
        Color back = EffectiveCaptionBackColor;
        int padX = Math.Max(2, (int)(emPixels * 0.35f));
        int padY = Math.Max(1, (int)(emPixels * 0.06f));

        // Safe margins as on TVs and the platforms' players: 5 % at the sides and the bottom.
        Rectangle safe = Rectangle.Inflate(area, -(int)(area.Width * 0.05), 0);
        safe.Height -= (int)(area.Height * 0.05);
        int bottomCursor = safe.Bottom;
        Dictionary<FontStyle, Font> fonts = new();
        Font FontFor(MediaCaptionRun run)
        {
            FontStyle style = baseStyle | (run.Bold ? FontStyle.Bold : 0) | (run.Italic ? FontStyle.Italic : 0) | (run.Underline ? FontStyle.Underline : 0);
            if (!fonts.TryGetValue(style, out Font? font))
            {
                font = new Font(family, emPixels * 72f / Math.Max(1f, g.DpiY), style, GraphicsUnit.Point);
                fonts[style] = font;
            }

            return font;
        }

        try
        {
            // Auto-placed cues stack from the bottom: the latest lowest, as on the platforms.
            for (int c = cues.Count - 1; c >= 0; c--)
            {
                MediaCaptionCue cue = cues[c];
                bool rtl = IsRightToLeftText(cue.Text);
                MediaCaptionAlignment align = cue.Alignment switch
                {
                    MediaCaptionAlignment.Start => rtl ? MediaCaptionAlignment.Right : MediaCaptionAlignment.Left,
                    MediaCaptionAlignment.End => rtl ? MediaCaptionAlignment.Left : MediaCaptionAlignment.Right,
                    _ => cue.Alignment,
                };

                // The cue box: size % of the width, at position % (anchored by the alignment), inside the area.
                int boxWidth = Math.Max(lineHeight * 2, (int)(safe.Width * Math.Clamp(cue.Size, 0, 100) / 100));
                double position = cue.Position ?? align switch
                {
                    MediaCaptionAlignment.Left => 0,
                    MediaCaptionAlignment.Right => 100,
                    _ => 50,
                };
                int anchorX = safe.X + (int)(safe.Width * position / 100);
                int boxX = align switch
                {
                    MediaCaptionAlignment.Left => anchorX,
                    MediaCaptionAlignment.Right => anchorX - boxWidth,
                    _ => anchorX - (boxWidth / 2),
                };
                boxX = Math.Clamp(boxX, safe.X, Math.Max(safe.X, safe.Right - boxWidth));
                boxWidth = Math.Min(boxWidth, safe.Width);

                List<List<(string Text, Font Font, MediaCaptionRun Run)>> lines = LayoutCaption(g, cue.Runs, FontFor, boxWidth - (padX * 2));
                int blockHeight = lines.Count * lineHeight;
                int top;
                if (cue.Line is not { } line)
                {
                    top = bottomCursor - blockHeight;
                    bottomCursor = top - (lineHeight / 6);
                }
                else if (cue.LineIsPercent)
                {
                    int anchorY = area.Y + (int)(area.Height * line / 100);
                    top = cue.LineAlignment switch
                    {
                        MediaCaptionLineAlignment.Center => anchorY - (blockHeight / 2),
                        MediaCaptionLineAlignment.End => anchorY - blockHeight,
                        _ => anchorY,
                    };
                }
                else
                {
                    top = line >= 0 ? area.Y + (int)(line * lineHeight) : area.Bottom + (int)((line + 1) * lineHeight) - blockHeight;
                }

                top = Math.Clamp(top, area.Y, Math.Max(area.Y, area.Bottom - blockHeight));
                for (int i = 0; i < lines.Count; i++)
                {
                    List<(string Text, Font Font, MediaCaptionRun Run)> words = lines[i];
                    int width = 0;
                    foreach ((string text, Font font, _) in words)
                    {
                        width += Measure(g, text, font);
                    }

                    if (width == 0)
                    {
                        continue;
                    }

                    int x = align switch
                    {
                        MediaCaptionAlignment.Left => boxX + padX,
                        MediaCaptionAlignment.Right => boxX + boxWidth - padX - width,
                        _ => boxX + ((boxWidth - width) / 2),
                    };
                    int y = top + (i * lineHeight);
                    Rectangle lineBox = new(x - padX, y + padY, width + (padX * 2), lineHeight - padY);
                    if (back.A > 0)
                    {
                        using SolidBrush brush = new(back);
                        g.FillRectangle(brush, lineBox);
                    }

                    string lineText = string.Empty;
                    foreach ((string text, Font font, _) in words)
                    {
                        int w = Measure(g, text, font);
                        Rectangle textBox = new(x, y, w + padX, lineHeight);
                        TextRenderer.DrawText(g, text, font, textBox, fore, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                        x += w;
                        lineText += text;
                    }

                    NTCaptionLines.Add((lineBox, lineText.Trim()));
                }
            }
        }
        finally
        {
            foreach (Font font in fonts.Values)
            {
                font.Dispose();
            }
        }
    }

    private static int Measure(Graphics g, string text, Font font)
        => text.Length == 0 ? 0 : TextRenderer.MeasureText(g, text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;

    /// <summary>Breaks styled runs into lines of at most <paramref name="maxWidth"/> pixels (at spaces; forced breaks at "\n").</summary>
    private static List<List<(string Text, Font Font, MediaCaptionRun Run)>> LayoutCaption(Graphics g, IReadOnlyList<MediaCaptionRun> runs, Func<MediaCaptionRun, Font> fontFor, int maxWidth)
    {
        var lines = new List<List<(string, Font, MediaCaptionRun)>> { new() };
        int width = 0;
        foreach (MediaCaptionRun run in runs)
        {
            if (run.Text == "\n")
            {
                lines.Add(new());
                width = 0;
                continue;
            }

            Font font = fontFor(run);

            // Words with their following space.
            int start = 0;
            while (start < run.Text.Length)
            {
                int space = run.Text.IndexOf(' ', start);
                int end = space < 0 ? run.Text.Length : space + 1;
                string word = run.Text[start..end];
                start = end;
                int w = Measure(g, word.TrimEnd(), font);
                List<(string, Font, MediaCaptionRun)> current = lines[^1];
                if (width > 0 && width + w > maxWidth)
                {
                    // The space ending the line is dropped.
                    if (current.Count > 0)
                    {
                        (string t, Font f, MediaCaptionRun r) = current[^1];
                        current[^1] = (t.TrimEnd(), f, r);
                    }

                    current = new();
                    lines.Add(current);
                    width = 0;
                }

                current.Add((word, font, run));
                width += Measure(g, word, font);
            }
        }

        // Trailing spaces and empty lines (a cue ending with a line break).
        foreach (List<(string Text, Font Font, MediaCaptionRun Run)> line in lines)
        {
            if (line.Count > 0)
            {
                (string t, Font f, MediaCaptionRun r) = line[^1];
                line[^1] = (t.TrimEnd(), f, r);
            }
        }

        while (lines.Count > 1 && lines[^1].Count == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>Whether the first strong character of the text is right to left (Hebrew, Arabic).</summary>
    private static bool IsRightToLeftText(string text)
    {
        foreach (char c in text)
        {
            if (c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿')
            {
                return true;
            }

            if (char.IsLetter(c))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    ///  Draws the captions in the video (or the content area), above the transport bar when it shows; their size
    ///  follows the video's height, so that they keep their size when the bar shows and hides.
    /// </summary>
    private void PaintCaptions(Graphics g, Rectangle content, Rectangle video)
    {
        Rectangle area = video.IsEmpty ? content : Rectangle.Intersect(video, ClientRectangle);
        int reference = area.Height;
        if (_bar.Visible && _bar.Top < area.Bottom)
        {
            area.Height = Math.Max(0, _bar.Top - area.Y);
        }

        PaintCaptions(g, area, reference);
    }
}
