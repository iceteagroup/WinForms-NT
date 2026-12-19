// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.ComponentModel;
using System.Drawing.Imaging;

namespace System.Windows.Forms.Tests;

public class PictureBoxTests : HeadlessTest
{
    /// <summary>A 40x20 image: red left half, blue right half.</summary>
    private static Bitmap CreateImage()
    {
        Bitmap bitmap = new(40, 20, PixelFormat.Format32bppArgb);
        using Graphics g = Graphics.FromImage(bitmap);
        g.FillRectangle(Brushes.Red, 0, 0, 20, 20);
        g.FillRectangle(Brushes.Blue, 20, 0, 20, 20);
        return bitmap;
    }

    private static Form CreateForm()
        => new() { FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(400, 120), StartPosition = FormStartPosition.Manual, BackColor = Color.White };

    [Fact]
    public void SizeModes_PlaceTheImage()
    {
        using Form form = CreateForm();
        using Bitmap image = CreateImage();
        PictureBox normal = new() { Bounds = new Rectangle(10, 10, 60, 60), Image = image, BackColor = Color.LightGray };
        PictureBox stretch = new() { Bounds = new Rectangle(80, 10, 60, 60), Image = image, SizeMode = PictureBoxSizeMode.StretchImage };
        PictureBox center = new() { Bounds = new Rectangle(150, 10, 60, 60), Image = image, SizeMode = PictureBoxSizeMode.CenterImage, BackColor = Color.LightGray };
        PictureBox zoom = new() { Bounds = new Rectangle(220, 10, 60, 60), Image = image, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.LightGray };
        PictureBox auto = new() { Location = new Point(290, 10), Image = image, SizeMode = PictureBoxSizeMode.AutoSize, BorderStyle = BorderStyle.FixedSingle };
        form.Controls.AddRange([normal, stretch, center, zoom, auto]);
        form.Show();

        Bitmap s = Snapshot(form, "PictureBox_SizeModes");
        int red = Color.Red.ToArgb(), blue = Color.Blue.ToArgb(), gray = Color.LightGray.ToArgb();

        // Normal: top-left, unscaled.
        Assert.Equal(red, s.GetPixel(10, 10).ToArgb());
        Assert.Equal(blue, s.GetPixel(10 + 39, 10 + 19).ToArgb());
        Assert.Equal(gray, s.GetPixel(10 + 41, 10 + 21).ToArgb());

        // Stretch: fills the box.
        Assert.Equal(red, s.GetPixel(80 + 5, 10 + 55).ToArgb());
        Assert.Equal(blue, s.GetPixel(80 + 55, 10 + 55).ToArgb());

        // Center: (60 - 40) / 2 = 10, (60 - 20) / 2 = 20.
        Assert.Equal(gray, s.GetPixel(150 + 9, 10 + 30).ToArgb());
        Assert.Equal(red, s.GetPixel(150 + 10, 10 + 20).ToArgb());
        Assert.Equal(blue, s.GetPixel(150 + 49, 10 + 39).ToArgb());
        Assert.Equal(gray, s.GetPixel(150 + 30, 10 + 19).ToArgb());

        // Zoom: 60x30 centered vertically (y 15..45).
        Assert.Equal(gray, s.GetPixel(220 + 30, 10 + 13).ToArgb());
        Assert.Equal(red, s.GetPixel(220 + 2, 10 + 17).ToArgb());
        Assert.Equal(blue, s.GetPixel(220 + 57, 10 + 43).ToArgb());
        Assert.Equal(gray, s.GetPixel(220 + 30, 10 + 47).ToArgb());

        // AutoSize: the image plus the border.
        Assert.Equal(new Size(42, 22), auto.Size);
        Assert.Equal(new Size(40, 20), auto.ClientSize);
        Assert.Equal(red, s.GetPixel(291, 11).ToArgb());
    }

    [Fact]
    public void BorderStyle_IsInTheNonClientArea()
    {
        using Form form = CreateForm();
        PictureBox box = new() { Bounds = new Rectangle(10, 10, 50, 50), BackColor = Color.Yellow };
        form.Controls.Add(box);
        form.Show();
        Assert.Equal(new Size(50, 50), box.ClientSize);

        box.BorderStyle = BorderStyle.Fixed3D;
        Assert.Equal(new Size(50, 50), box.Size);
        Assert.Equal(new Size(46, 46), box.ClientSize);

        box.BorderStyle = BorderStyle.FixedSingle;
        Assert.Equal(new Size(48, 48), box.ClientSize);
        Bitmap s = Snapshot(form, "PictureBox_Border");
        Assert.Equal(Color.Yellow.ToArgb(), s.GetPixel(11, 11).ToArgb());
        Assert.NotEqual(Color.Yellow.ToArgb(), s.GetPixel(10, 10).ToArgb());
    }

    [Fact]
    public void Load_FromFile()
    {
        string file = Path.Combine(Path.GetTempPath(), $"pb-{Guid.NewGuid():N}.png");
        using (Bitmap image = CreateImage())
        {
            image.Save(file, ImageFormat.Png);
        }

        try
        {
            using PictureBox box = new();
            box.Load(file);
            Assert.Equal(file, box.ImageLocation);
            Assert.NotNull(box.Image);
            Assert.Equal(new Size(40, 20), box.Image.Size);

            using PictureBox missing = new();
            Assert.ThrowsAny<Exception>(() => missing.Load(file + ".missing"));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void LoadAsync_RaisesLoadCompleted_AndShowsTheErrorImageOnFailure()
    {
        string file = Path.Combine(Path.GetTempPath(), $"pb-{Guid.NewGuid():N}.png");
        using (Bitmap image = CreateImage())
        {
            image.Save(file, ImageFormat.Png);
        }

        try
        {
            using Form form = CreateForm();
            PictureBox box = new() { Bounds = new Rectangle(10, 10, 100, 100) };
            PictureBox bad = new() { Bounds = new Rectangle(120, 10, 100, 100), BorderStyle = BorderStyle.FixedSingle };
            form.Controls.AddRange([box, bad]);
            form.Show();

            AsyncCompletedEventArgs? done = null, failed = null;
            box.LoadCompleted += (s, e) => done = e;
            bad.LoadCompleted += (s, e) => failed = e;
            box.LoadAsync(file);
            bad.LoadAsync(file + ".missing");

            DateTime end = DateTime.UtcNow.AddSeconds(10);
            while ((done is null || failed is null) && DateTime.UtcNow < end)
            {
                NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
            }

            Assert.NotNull(done);
            Assert.Null(done.Error);
            Assert.Equal(new Size(40, 20), box.Image!.Size);

            Assert.NotNull(failed);
            Assert.NotNull(failed.Error);
            Assert.Same(bad.ErrorImage, bad.Image);

            // The error image is drawn centered.
            Snapshot(form, "PictureBox_LoadAsync");
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void DefaultImages_AreLoadedFromResources()
    {
        using PictureBox box = new();
        Assert.NotNull(box.InitialImage);
        Assert.NotNull(box.ErrorImage);
        Assert.Equal(new Size(16, 16), box.ErrorImage.Size);
        Assert.Equal(new Size(16, 16), box.InitialImage.Size);
    }

    [Fact]
    public void ImageAnimator_AdvancesTheFramesOfAnAnimatedGif()
    {
        using Image gif = Image.FromStream(new MemoryStream(AnimatedGif.Create(
            [Color.Red, Color.Lime, Color.Blue], delayCentiseconds: 30)));

        // 300 ms frames: after the first change, the animation is back on the red frame only after 600 ms more, so a
        // slow machine still sees a non-red frame when UpdateFrames runs (with 50 ms frames it could wrap around).

        Assert.True(ImageAnimator.CanAnimate(gif));
        using Bitmap still = CreateImage();
        Assert.False(ImageAnimator.CanAnimate(still));
        Assert.False(ImageAnimator.CanAnimate(null));

        int changes = 0;
        int threadId = -1;
        EventHandler handler = (s, e) =>
        {
            Assert.Same(gif, s);
            threadId = Environment.CurrentManagedThreadId;
            Interlocked.Increment(ref changes);
        };

        ImageAnimator.Animate(gif, handler);
        try
        {
            Assert.Equal(Color.Red.ToArgb(), ((Bitmap)gif).GetPixel(1, 1).ToArgb());
            SpinWait.SpinUntil(() => Volatile.Read(ref changes) >= 1, TimeSpan.FromSeconds(5));
            Assert.True(changes >= 1);
            Assert.NotEqual(Environment.CurrentManagedThreadId, threadId);

            // The frame is selected when the owner updates the frames.
            ImageAnimator.UpdateFrames(gif);
            Assert.NotEqual(Color.Red.ToArgb(), ((Bitmap)gif).GetPixel(1, 1).ToArgb());
        }
        finally
        {
            ImageAnimator.StopAnimate(gif, handler);
        }

        int stopped = Volatile.Read(ref changes);
        Thread.Sleep(200);
        Assert.Equal(stopped, Volatile.Read(ref changes));
    }

    [Fact]
    public void ImageAnimator_HonorsTheLoopCount()
    {
        using Image gif = Image.FromStream(new MemoryStream(AnimatedGif.Create(
            [Color.Red, Color.Lime], delayCentiseconds: 2, loopCount: 1)));

        int changes = 0;
        EventHandler handler = (s, e) => Interlocked.Increment(ref changes);
        ImageAnimator.Animate(gif, handler);
        try
        {
            Thread.Sleep(500);

            // One loop: red -> lime, then the animation stops on the last frame.
            Assert.Equal(1, Volatile.Read(ref changes));
            ImageAnimator.UpdateFrames();
            Assert.Equal(Color.Lime.ToArgb(), ((Bitmap)gif).GetPixel(1, 1).ToArgb());
        }
        finally
        {
            ImageAnimator.StopAnimate(gif, handler);
        }
    }

    [Fact]
    public void PictureBox_AnimatesGifs()
    {
        using Image gif = Image.FromStream(new MemoryStream(AnimatedGif.Create([Color.Red, Color.Lime], delayCentiseconds: 5)));
        using Form form = CreateForm();
        PictureBox box = new() { Bounds = new Rectangle(10, 10, 30, 30), Image = gif };
        form.Controls.Add(box);
        form.Show();

        Bitmap s = Snapshot(form, "PictureBox_Gif0");
        Assert.Equal(Color.Red.ToArgb(), s.GetPixel(12, 12).ToArgb());

        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (WindowOf(form).Surface!.GetPixel(12, 12).ToArgb() != Color.Lime.ToArgb() && DateTime.UtcNow < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }

        Assert.Equal(Color.Lime.ToArgb(), WindowOf(form).Surface!.GetPixel(12, 12).ToArgb());

        // Disabled or hidden boxes stop animating.
        box.Visible = false;
        box.Image = null;
    }
}

/// <summary>Builds GIF89a files with solid-color frames.</summary>
internal static class AnimatedGif
{
    internal static byte[] Create(Color[] frames, int delayCentiseconds, int? loopCount = 0, int width = 8, int height = 8)
    {
        MemoryStream ms = new();
        BinaryWriter w = new(ms);
        w.Write("GIF89a"u8);
        w.Write((ushort)width);
        w.Write((ushort)height);

        // Global color table of 4 entries (2 bits): the frame colors.
        w.Write((byte)0b1000_0001);
        w.Write((byte)0);
        w.Write((byte)0);
        for (int i = 0; i < 4; i++)
        {
            Color c = i < frames.Length ? frames[i] : Color.Black;
            w.Write(c.R);
            w.Write(c.G);
            w.Write(c.B);
        }

        if (loopCount is int loops)
        {
            w.Write([0x21, 0xFF, 0x0B]);
            w.Write("NETSCAPE2.0"u8);
            w.Write([0x03, 0x01]);
            w.Write((ushort)loops);
            w.Write((byte)0);
        }

        for (int f = 0; f < frames.Length; f++)
        {
            // Graphic control extension: the delay.
            w.Write([0x21, 0xF9, 0x04, 0x00]);
            w.Write((ushort)delayCentiseconds);
            w.Write([0x00, 0x00]);

            // Image descriptor.
            w.Write((byte)0x2C);
            w.Write((ushort)0);
            w.Write((ushort)0);
            w.Write((ushort)width);
            w.Write((ushort)height);
            w.Write((byte)0);

            // LZW data, minimum code size 2: a clear code before every pixel keeps the codes 3 bits wide.
            w.Write((byte)2);
            List<int> codes = [];
            for (int p = 0; p < width * height; p++)
            {
                codes.Add(4);
                codes.Add(f);
            }

            codes.Add(5);
            List<byte> data = [];
            int buffer = 0, bits = 0;
            foreach (int code in codes)
            {
                buffer |= code << bits;
                bits += 3;
                while (bits >= 8)
                {
                    data.Add((byte)buffer);
                    buffer >>= 8;
                    bits -= 8;
                }
            }

            if (bits > 0)
            {
                data.Add((byte)buffer);
            }

            for (int i = 0; i < data.Count; i += 255)
            {
                int n = Math.Min(255, data.Count - i);
                w.Write((byte)n);
                w.Write(data.GetRange(i, n).ToArray());
            }

            w.Write((byte)0);
        }

        w.Write((byte)0x3B);
        return ms.ToArray();
    }
}
