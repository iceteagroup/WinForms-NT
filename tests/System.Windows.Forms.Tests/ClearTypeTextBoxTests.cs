// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

/// <summary>
///  ClearType text in the text boxes (<see cref="NTTextEngine.ClearTypeText"/>): at 100 % on a ClearType desktop with
///  a windows11 theme, TextBox and RichTextBox draw subpixel text and measure the advances it is drawn with (the
///  unhinted ones), so the caret and the selection sit where the glyphs are; the selection blends per channel over the
///  highlight color; transparent backgrounds and other scales stay grayscale.
/// </summary>
public class ClearTypeTextBoxTests : HeadlessTest
{
    private const string Sample = "Hamburgefonstiv WAVE 0123 illumination";

    private static (Form Form, T Box) Show<T>(T box, float scale = 1f)
        where T : Control
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(20, 20),
            ClientSize = new Size(360, 120),
            BackColor = Color.White,
        };
        box.Location = new Point(10, 10);
        box.Width = 330;
        form.Controls.Add(box);
        form.Show();
        DoEvents();
        return (form, box);
    }

    private static int Colored(Bitmap b, Rectangle area)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(b.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(b.Width, area.Right); x++)
            {
                Color c = b.GetPixel(x, y);
                count += Math.Abs(c.R - c.B) > 24 ? 1 : 0;
            }
        }

        return count;
    }

    // The device rectangle of a control in the snapshot of its form (scale 1).
    private static Rectangle AreaOf(Form form, Control control)
        => new(form.PointToClient(control.PointToScreen(Point.Empty)), control.ClientSize);

    // The rightmost column with ink (darker than the background) in a row band of the area.
    private static int InkRight(Bitmap b, Rectangle area)
    {
        for (int x = Math.Min(b.Width, area.Right) - 1; x >= area.Left; x--)
        {
            for (int y = area.Top; y < area.Bottom; y++)
            {
                Color c = b.GetPixel(x, y);
                if (c.R + c.G + c.B < 3 * 200)
                {
                    return x;
                }
            }
        }

        return -1;
    }

    [Fact]
    public void TextBox_OnAClearTypeDesktop_DrawsSubpixelText_WithTheCaretWhereTheGlyphsAre()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        (Form form, TextBox box) = Show(new TextBox { Text = Sample, BorderStyle = BorderStyle.None, BackColor = Color.White });
        using (form)
        {
            box.Select(0, 0);
            Bitmap surface = Snapshot(form, "ClearType_TextBox_100");
            Assert.True(box.NTEngine.ClearTypeText);
            Rectangle area = AreaOf(form, box);
            Assert.True(Colored(surface, area) > 40, $"{Colored(surface, area)} colored pixels");

            // The end of the text measured by the editor (EM_POSFROMCHAR of the last character + its advance) is where
            // the ink ends: within a pixel and a half (the glyph's side bearing).
            int last = Sample.Length - 1;
            Point lastChar = box.GetPositionFromCharIndex(last);
            box.Select(Sample.Length, 0);
            Rectangle caret = box.NTEngine.CaretBounds;
            int inkRight = InkRight(surface, new Rectangle(area.X, area.Y, area.Width, box.Height)) - area.X;
            Assert.True(lastChar.X < caret.X, $"last char at {lastChar.X}, end caret at {caret.X}");
            Assert.InRange(inkRight - caret.X, -3, 1);
        }
    }

    [Fact]
    public void TextBox_Selection_BlendsPerChannelOverTheHighlight()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        (Form form, TextBox box) = Show(new TextBox { Text = Sample, BorderStyle = BorderStyle.None, BackColor = Color.White });
        using (form)
        {
            box.Focus();
            box.Select(0, 15);
            Bitmap surface = Snapshot(form, "ClearType_TextBox_Selection_100");
            Rectangle area = AreaOf(form, box);
            int right = area.X + box.GetPositionFromCharIndex(15).X;
            Color highlight = NTTheme.Resolve(SystemColors.Highlight);
            Color text = NTTheme.Resolve(SystemColors.HighlightText);

            // Grayscale coverage between the highlight and the text color is the same fraction on every channel;
            // subpixel coverage is not.
            int perChannel = 0;
            for (int y = area.Top; y < area.Top + box.Height; y++)
            {
                for (int x = area.Left; x < right; x++)
                {
                    Color c = surface.GetPixel(x, y);
                    float Fraction(int value, int from, int to) => to == from ? 0 : (value - from) / (float)(to - from);
                    float r = Fraction(c.R, highlight.R, text.R), g = Fraction(c.G, highlight.G, text.G), b = Fraction(c.B, highlight.B, text.B);
                    if (Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b)) > 0.25f)
                    {
                        perChannel++;
                    }
                }
            }

            Assert.True(perChannel > 20, $"{perChannel} pixels with per-channel coverage in the selection");
        }
    }

    [Fact]
    public void TextBox_WithoutClearType_OrAt150Percent_StaysGrayscale_WithHintedAdvances()
    {
        (Form form, TextBox box) = Show(new TextBox { Text = Sample, BorderStyle = BorderStyle.None, BackColor = Color.White });
        using (form)
        {
            box.Select(0, 0);
            Bitmap surface = Snapshot(form, "ClearType_TextBox_Grayscale");
            Assert.False(box.NTEngine.ClearTypeText);
            Assert.Equal(0, Colored(surface, AreaOf(form, box)));
        }

        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        (form, box) = Show(new TextBox { Text = Sample, BorderStyle = BorderStyle.None, BackColor = Color.White }, scale: 1.5f);
        using (form)
        {
            DoEvents();
            Assert.False(box.NTEngine.ClearTypeText);
        }
    }

    [Fact]
    public void Engine_TransparentBackground_FallsBackToGrayscale()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        Application.SetTheme("windows11-light");
        using Font font = new("DejaVu Sans", 9f);
        NTTextEditor editor = new() { Font = font, TextArea = new Rectangle(2, 2, 300, 20) };
        editor.SetText(Sample);
        using Bitmap bitmap = new(320, 24, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            editor.Paint(g, new Rectangle(0, 0, 320, 24), Color.Black, Color.Transparent, showSelection: false, showCaret: false);
        }

        Assert.False(editor.ClearTypeText);
        Assert.Equal(0, Colored(bitmap, new Rectangle(0, 0, 320, 24)));

        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.White);
            editor.Paint(g, new Rectangle(0, 0, 320, 24), Color.Black, Color.White, showSelection: false, showCaret: false);
        }

        Assert.True(editor.ClearTypeText);
        Assert.True(Colored(bitmap, new Rectangle(0, 0, 320, 24)) > 40);
    }

    [Fact]
    public void RichTextBox_OnAClearTypeDesktop_DrawsSubpixelText()
    {
        Platform.TextSmoothing = NTTextSmoothing.WindowsDefault;
        (Form form, RichTextBox box) = Show(new RichTextBox { Text = Sample, BorderStyle = BorderStyle.None, Height = 60, ScrollBars = RichTextBoxScrollBars.None });
        using (form)
        {
            box.Select(Sample.Length, 0);
            Bitmap surface = Snapshot(form, "ClearType_RichTextBox_100");
            Assert.True(box.NTEngine.ClearTypeText);
            Rectangle area = AreaOf(form, box);
            Assert.True(Colored(surface, area) > 40, $"{Colored(surface, area)} colored pixels");
            int inkRight = InkRight(surface, new Rectangle(area.X, area.Y, area.Width, 24)) - area.X;
            Assert.InRange(inkRight - box.NTEngine.CaretBounds.X, -3, 1);
        }
    }
}
