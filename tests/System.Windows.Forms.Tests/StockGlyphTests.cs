// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Text;

namespace System.Windows.Forms.Tests;

/// <summary>The stock symbols of the controls, drawn from the theme class GLYPH (NTStockGlyphs).</summary>
public class StockGlyphTests : HeadlessTest
{
    private static readonly Color s_red = Color.FromArgb(255, 0, 0);
    private static readonly Color s_green = Color.FromArgb(0, 255, 0);
    private static readonly Color s_blue = Color.FromArgb(0, 0, 255);

    private static void SetTheme(string parts, string baseTheme = "windows11-light")
        => Application.SetTheme(new MemoryStream(Encoding.UTF8.GetBytes($$"""{ "name": "glyphs", "base": "{{baseTheme}}", "parts": { {{parts}} } }""")));

    private static string CreatePng(Color left, Color right)
    {
        using Bitmap bitmap = new(16, 16);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            using SolidBrush l = new(left), r = new(right);
            g.FillRectangle(l, 0, 0, 8, 16);
            g.FillRectangle(r, 8, 0, 8, 16);
        }

        using MemoryStream stream = new();
        bitmap.Save(stream, ImageFormat.Png);
        return Convert.ToBase64String(stream.ToArray());
    }

    private static Bitmap Paint(Action<Graphics> paint)
    {
        Bitmap bitmap = new(16, 16);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(Color.White);
        paint(g);
        return bitmap;
    }

    private static int Count(Bitmap bitmap, Color color)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                count += bitmap.GetPixel(x, y).ToArgb() == color.ToArgb() ? 1 : 0;
            }
        }

        return count;
    }

    private static Bitmap PaintItem(ToolStripRenderer renderer, ToolStripItem item)
        => Paint(g => renderer.DrawItemImage(new ToolStripItemImageRenderEventArgs(g, item, new Rectangle(0, 0, 16, 16))));

    [Fact]
    public void EveryGlyph_HasAShapeInEveryTheme()
    {
        foreach (string name in Application.BuiltInThemes)
        {
            Application.SetTheme(name);
            foreach (NTStockGlyph glyph in Enum.GetValues<NTStockGlyph>())
            {
                if (glyph != NTStockGlyph.None)
                {
                    using Bitmap bitmap = Paint(g => NTStockGlyphs.Draw(g, glyph, new Rectangle(0, 0, 16, 16), Color.Black));
                    Assert.True(Count(bitmap, Color.White) is > 20 and < 250, $"{name}: {glyph}");
                }
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BindingNavigator_DrawsTheThemeGlyphs_InTheTextColorOrTheThemeColor(bool systemRenderer)
    {
        using BindingNavigator navigator = new(true);
        ToolStripRenderer renderer = systemRenderer ? new ToolStripSystemRenderer() : new ToolStripProfessionalRenderer();
        ToolStripItem item = navigator.DeleteItem!;
        item.Enabled = true;
        item.ForeColor = s_blue;
        Assert.Equal(new Size(16, 16), item.Image!.Size);

        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.True(Count(bitmap, s_blue) > 20);
        }

        SetTheme("""
            "GLYPH/Delete": { "glyph": "square", "glyphSize": 10, "glyphColor": "#FF0000" },
            "GLYPH/Delete/4": { "glyphColor": "#00FF00" }
            """);
        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.Equal(100, Count(bitmap, s_red));
        }

        item.Enabled = false;
        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.Equal(100, Count(bitmap, s_green));
        }

        // The images of the application are drawn as they are.
        item.Enabled = true;
        using Bitmap own = new(16, 16);
        using (Graphics g = Graphics.FromImage(own))
        {
            g.Clear(s_green);
        }

        item.Image = own;
        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.True(Count(bitmap, s_green) > 200);
        }
    }

    [Fact]
    public void ThemeImage_ReplacesTheGlyph_AndIsMirroredRightToLeft()
    {
        SetTheme($$"""
            "GLYPH/MoveFirst": { "image": "{{CreatePng(s_red, s_blue)}}" }
            """);
        using BindingNavigator navigator = new(true);
        ToolStripItem item = navigator.MoveFirstItem!;
        item.Enabled = true;
        ToolStripProfessionalRenderer renderer = new();
        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.Equal(s_red, bitmap.GetPixel(3, 8));
            Assert.Equal(s_blue, bitmap.GetPixel(12, 8));
        }

        item.RightToLeft = RightToLeft.Yes;
        using (Bitmap bitmap = PaintItem(renderer, item))
        {
            Assert.Equal(s_blue, bitmap.GetPixel(3, 8));
            Assert.Equal(s_red, bitmap.GetPixel(12, 8));
        }
    }

    [Fact]
    public void ImageList_KeepsTheGlyphOfItsImages()
    {
        using ImageList list = new() { ImageSize = new Size(32, 32) };
        list.Images.Add(NTStockGlyphs.CreateImage(NTStockGlyph.Print));
        list.Images.Add(new Bitmap(16, 16));
        Assert.Equal(NTStockGlyph.Print, NTStockGlyphs.Find(list.Images[0]));
        Assert.Equal(NTStockGlyph.None, NTStockGlyphs.Find(list.Images[1]));
    }

    [Fact]
    public void Arrows_AreTheTrianglesOfWindows_InTheClassicTheme()
    {
        using Bitmap bitmap = Paint(g =>
        {
            Color color = SystemColors.ControlText;
            Assert.True(NTStockGlyphs.DrawArrow(g, NTStockGlyph.ComboBoxArrow, ArrowDirection.Down, new Point(8, 8), ref color));
            Application.SetTheme("classic");
            Assert.False(NTStockGlyphs.DrawArrow(g, NTStockGlyph.ComboBoxArrow, ArrowDirection.Down, new Point(8, 8), ref color));
            Assert.False(NTThemedFrames.DrawStatusStripGrip(g, new Rectangle(0, 0, 12, 12), rightToLeft: false));

            // The color of the theme also applies to the triangle.
            SetTheme(""" "GLYPH/ComboBoxArrow": { "glyphColor": "#FF0000" } """, "classic");
            Assert.False(NTStockGlyphs.DrawArrow(g, NTStockGlyph.ComboBoxArrow, ArrowDirection.Down, new Point(8, 8), ref color));
            Assert.Equal(s_red.ToArgb(), color.ToArgb());
        });
    }

    [Theory]
    [InlineData((int)ArrowDirection.Down, 8, 3, 8, 12)]
    [InlineData((int)ArrowDirection.Up, 8, 12, 8, 3)]
    [InlineData((int)ArrowDirection.Right, 3, 8, 12, 8)]
    [InlineData((int)ArrowDirection.Left, 12, 8, 3, 8)]
    public void ArrowImage_IsTurnedToTheDirection(int direction, int startX, int startY, int endX, int endY)
    {
        // Submenu arrow images point to the right, from red to blue.
        SetTheme($$"""
            "GLYPH/SubmenuArrow": { "image": "{{CreatePng(s_red, s_blue)}}", "glyphSize": 16 }
            """);
        using Bitmap bitmap = Paint(g =>
        {
            Color color = Color.Black;
            Assert.True(NTStockGlyphs.DrawArrow(g, NTStockGlyph.SubmenuArrow, (ArrowDirection)direction, new Point(8, 8), ref color));
        });
        Assert.Equal(s_red, bitmap.GetPixel(startX, startY));
        Assert.Equal(s_blue, bitmap.GetPixel(endX, endY));
    }

    [Fact]
    public void RowHeadersAndErrorIcon_FollowTheTheme()
    {
        SetTheme("""
            "GLYPH/RowNew": { "glyph": "square", "glyphSize": 6, "glyphColor": "#FF0000" },
            "GLYPH/Error": { "glyphColor": "#0000FF" }
            """);
        using Bitmap row = Paint(g => NTGridGlyphs.Draw(g, NTGridGlyph.NewRow, new Rectangle(2, 2, 12, 11), Color.Black, rightToLeft: false));
        Assert.True(Count(row, s_red) >= 9);
        Assert.Equal(0, Count(row, Color.Black));

        using Bitmap error = Paint(g => NTGridGlyphs.DrawError(g, new Rectangle(2, 2, 12, 11)));
        Assert.True(Count(error, s_blue) > 40);
    }

    [Theory]
    [InlineData("Black", "White")]
    [InlineData("White", "Black")]
    public void PictureBox_ErrorImage_IsVisibleOnItsBackground(string background, string expected)
    {
        using Form form = new() { ClientSize = new Size(200, 100), StartPosition = FormStartPosition.Manual };
        PictureBox box = new() { BackColor = Color.FromName(background), Bounds = new Rectangle(10, 10, 40, 40), SizeMode = PictureBoxSizeMode.CenterImage };
        box.Image = box.ErrorImage;
        form.Controls.Add(box);
        form.Show();
        DoEvents();
        using Bitmap bitmap = new(40, 40);
        box.DrawToBitmap(bitmap, new Rectangle(0, 0, 40, 40));
        Assert.True(Count(bitmap, Color.FromArgb(Color.FromName(expected).ToArgb())) > 30);
    }
}
