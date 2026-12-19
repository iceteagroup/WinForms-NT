// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

public class ImageListTests : HeadlessTest
{
    private static Bitmap Solid(int width, int height, Color color)
    {
        Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.Clear(color);
        return bitmap;
    }

    internal static void Save(Bitmap bitmap, string name)
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
        Directory.CreateDirectory(directory);
        bitmap.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    /// <summary>An SVG image (System.Drawing.Managed's SvgImage) is added like a bitmap and drawn at ImageSize.</summary>
    [Fact]
    public void Add_TakesAnSvgImage_AndDrawsItAtImageSize()
    {
        const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="8" height="8"><rect width="8" height="8" fill="#FF0000"/></svg>""";
        using ImageList list = new() { ImageSize = new Size(24, 24), ColorDepth = ColorDepth.Depth32Bit };
        using Image svg = Image.FromStream(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Svg)));
        Assert.IsType<System.Drawing.Svg.SvgImage>(svg);
        list.Images.Add("square", svg);
        Assert.Equal(1, list.Images.Count);
        Assert.Equal("square", list.Images.Keys[0]);
        using Bitmap drawn = (Bitmap)list.Images[0];
        Assert.Equal(new Size(24, 24), drawn.Size);
        Assert.Equal(Color.Red.ToArgb(), drawn.GetPixel(20, 20).ToArgb());
    }

    [Fact]
    public void Add_ScalesToImageSize_AndKeepsKeys()
    {
        using ImageList list = new() { ImageSize = new Size(16, 16) };
        list.Images.Add("red", Solid(32, 32, Color.Red));
        list.Images.Add("green", Solid(16, 16, Color.Lime));
        list.Images.Add(Solid(8, 8, Color.Blue));

        Assert.Equal(3, list.Images.Count);
        Assert.False(list.HandleCreated);
        Assert.Equal(1, list.Images.IndexOfKey("green"));
        Assert.True(list.Images.ContainsKey("RED"));
        Assert.Equal(new[] { "red", "green", string.Empty }, list.Images.Keys.Cast<string>().ToArray());

        Image image = list.Images[0];
        Assert.True(list.HandleCreated);
        Assert.Equal(new Size(16, 16), image.Size);
        Assert.Equal(Color.Red.ToArgb(), ((Bitmap)image).GetPixel(8, 8).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), ((Bitmap)list.Images[2]).GetPixel(15, 15).ToArgb());

        // Adding after the store exists works too.
        list.Images.Add("yellow", Solid(16, 16, Color.Yellow));
        Assert.Equal(4, list.Images.Count);
        Assert.Equal(3, list.Images.IndexOfKey("yellow"));

        list.Images.RemoveByKey("green");
        Assert.Equal(3, list.Images.Count);
        Assert.Equal(-1, list.Images.IndexOfKey("green"));
        Assert.Equal(Color.Blue.ToArgb(), ((Bitmap)list.Images[1]).GetPixel(0, 0).ToArgb());

        list.Images.Clear();
        Assert.Empty(list.Images);
    }

    [Fact]
    public void AddStrip_SplitsImages()
    {
        using ImageList list = new() { ImageSize = new Size(10, 10) };
        using Bitmap strip = new(30, 10, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(strip))
        {
            g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
            g.FillRectangle(Brushes.Lime, 10, 0, 10, 10);
            g.FillRectangle(Brushes.Blue, 20, 0, 10, 10);
        }

        list.Images.AddStrip(strip);
        Assert.Equal(3, list.Images.Count);
        Assert.Equal(Color.Lime.ToArgb(), ((Bitmap)list.Images[1]).GetPixel(5, 5).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), ((Bitmap)list.Images[2]).GetPixel(5, 5).ToArgb());
    }

    [Fact]
    public void TransparentColor_IsApplied()
    {
        using ImageList list = new() { ImageSize = new Size(8, 8), TransparentColor = Color.Magenta };
        using Bitmap bitmap = Solid(8, 8, Color.Magenta);
        bitmap.SetPixel(4, 4, Color.Black);
        list.Images.Add(bitmap);

        Bitmap result = (Bitmap)list.Images[0];
        Assert.Equal(0, result.GetPixel(0, 0).A);
        Assert.Equal(Color.Black.ToArgb(), result.GetPixel(4, 4).ToArgb());
    }

    [Fact]
    public void Draw_PaintsImageWithAlpha()
    {
        using ImageList list = new() { ImageSize = new Size(16, 16) };
        Bitmap half = new(16, 16, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(half))
        {
            g.FillRectangle(Brushes.Red, 0, 0, 8, 16);
        }

        list.Images.Add(half);
        list.Images.Add(Solid(16, 16, Color.Blue));

        using Bitmap target = Solid(60, 20, Color.White);
        using (Graphics g = Graphics.FromImage(target))
        {
            list.Draw(g, 2, 2, 0);
            list.Draw(g, new Point(22, 2), 1);
            list.Draw(g, 40, 0, 20, 20, 1);
        }

        Save(target, "ImageList_Draw");
        Assert.Equal(Color.Red.ToArgb(), target.GetPixel(4, 10).ToArgb());
        Assert.Equal(Color.White.ToArgb(), target.GetPixel(14, 10).ToArgb()); // transparent half
        Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(30, 10).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), target.GetPixel(58, 18).ToArgb()); // stretched
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            using Graphics g = Graphics.FromImage(target);
            list.Draw(g, 0, 0, 5);
        });
    }

    [Fact]
    public void ImageStream_RoundTrips()
    {
        using ImageList list = new() { ImageSize = new Size(12, 10), ColorDepth = ColorDepth.Depth24Bit };
        for (int i = 0; i < 6; i++)
        {
            Bitmap bitmap = Solid(12, 10, Color.FromArgb(255, i * 40, 255 - i * 40, 100));
            bitmap.SetPixel(0, 0, Color.Transparent);
            list.Images.Add(bitmap);
        }

        ImageListStreamer streamer = list.ImageStream!;
        byte[] data = streamer.Serialize();
        Assert.Equal("MSFt"u8.ToArray(), data[..4]);

        using ImageList copy = new();
        copy.ImageStream = new ImageListStreamer(data);
        Assert.Equal(6, copy.Images.Count);
        Assert.Equal(new Size(12, 10), copy.ImageSize);
        Assert.Equal(ColorDepth.Depth24Bit, copy.ColorDepth);
        for (int i = 0; i < 6; i++)
        {
            Bitmap image = (Bitmap)copy.Images[i];
            Assert.Equal(Color.FromArgb(255, i * 40, 255 - i * 40, 100).ToArgb(), image.GetPixel(5, 5).ToArgb());
            Assert.Equal(0, image.GetPixel(0, 0).A);
        }
    }

    [Fact]
    public void ImageStream_ReadsWindowsDownlevelFormat_WithMask()
    {
        // A hand-made comctl32 stream: 2 images 4x4 in an 8bpp... here 24bpp single-row strip with a 1bpp mask.
        using MemoryStream stream = new();
        BinaryWriter w = new(stream);
        w.Write((ushort)0x4C49); w.Write((ushort)0x101); w.Write((short)2); w.Write((short)4); w.Write((short)4);
        w.Write((short)4); w.Write((short)4); w.Write(0xFFFFFFFF); w.Write((short)(0x18 | 1));
        for (int i = 0; i < 4; i++)
        {
            w.Write((short)-1);
        }

        void WriteDib(int width, int height, int bpp, uint[] palette, byte[] bits)
        {
            w.Write((byte)'B'); w.Write((byte)'M'); w.Write(0); w.Write(0); w.Write(14 + 40 + palette.Length * 4);
            w.Write(40); w.Write(width); w.Write(height); w.Write((short)1); w.Write((short)bpp); w.Write(0); w.Write(bits.Length);
            w.Write(0); w.Write(0); w.Write(palette.Length); w.Write(0);
            foreach (uint c in palette)
            {
                w.Write(c);
            }

            w.Write(bits);
        }

        // Image: 8x4, 24bpp, bottom-up; left image red, right image blue.
        byte[] bits = new byte[24 * 4];
        for (int y = 0; y < 4; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                int o = y * 24 + x * 3;
                if (x < 4)
                {
                    bits[o + 2] = 255;
                }
                else
                {
                    bits[o] = 255;
                }
            }
        }

        WriteDib(8, 4, 24, [], bits);

        // Mask: the top-left pixel of the first image is transparent (top row = last DIB row).
        byte[] mask = new byte[4 * 4];
        mask[3 * 4] = 0x80;
        WriteDib(8, 4, 1, [0, 0xFFFFFF], mask);

        stream.Position = 0;
        using ImageList list = new();
        list.ImageStream = new ImageListStreamer(stream.ToArray());
        Assert.Equal(2, list.Images.Count);
        Assert.Equal(new Size(4, 4), list.ImageSize);
        Bitmap first = (Bitmap)list.Images[0];
        Assert.Equal(0, first.GetPixel(0, 0).A);
        Assert.Equal(Color.Red.ToArgb(), first.GetPixel(1, 0).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), ((Bitmap)list.Images[1]).GetPixel(2, 2).ToArgb());
    }

    [Fact]
    public void Icons_AreAddedAndScaled()
    {
        using ImageList list = new() { ImageSize = new Size(24, 24) };
        list.Images.Add("info", SystemIcons.Information);
        Bitmap image = (Bitmap)list.Images[0];
        Assert.Equal(new Size(24, 24), image.Size);
        Assert.Equal(255, image.GetPixel(12, 12).A);
    }

    [Fact]
    public void ImageIndexConverter_ListsIndexes()
    {
        ImageIndexConverter converter = new();
        Assert.Equal("(none)", converter.ConvertTo(null, null, -1, typeof(string)));
        Assert.Equal(3, converter.ConvertFrom(null, null, "3"));
    }
}
