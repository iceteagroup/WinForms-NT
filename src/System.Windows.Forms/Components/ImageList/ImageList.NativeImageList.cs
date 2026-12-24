// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Windows.Forms;

public sealed partial class ImageList
{
    /// <summary>
    ///  The managed replacement of the Windows HIMAGELIST: a list of 32bpp ARGB bitmaps of <see cref="ImageSize"/>.
    ///  Its methods mirror the ImageList_* functions the upstream code called. The "handle" is a managed identifier.
    /// </summary>
    internal sealed class NativeImageList : IDisposable
    {
        private static long s_nextId = 0x10000;
        private readonly List<Bitmap> _images = [];

        public NativeImageList(Size imageSize)
        {
            ImageSize = imageSize;
            HIMAGELIST = (nint)Interlocked.Increment(ref s_nextId);
        }

        /// <summary>The managed identifier that stands for the HIMAGELIST.</summary>
        internal nint HIMAGELIST { get; private set; }

        internal Size ImageSize { get; }

        internal int Count => _images.Count;

        /// <summary>The overlay images (ImageList_SetOverlayImage), kept for the stream format.</summary>
        internal short[] OverlayIndexes { get; } = [-1, -1, -1, -1];

        /// <summary>The stored image at <paramref name="index"/> (not a copy).</summary>
        internal Bitmap this[int index] => _images[index];

        /// <summary>
        ///  Adds <paramref name="bitmap"/> (ImageList_Add): a bitmap wider than the image size is split into several
        ///  images, other sizes are scaled. Returns the index of the first image added.
        /// </summary>
        internal int Add(Bitmap bitmap)
        {
            int first = _images.Count;
            int cx = ImageSize.Width;
            if (bitmap.Height == ImageSize.Height && bitmap.Width > cx && bitmap.Width % cx == 0)
            {
                for (int x = 0; x < bitmap.Width; x += cx)
                {
                    _images.Add(Copy(bitmap, new Rectangle(x, 0, cx, ImageSize.Height)));
                }
            }
            else
            {
                _images.Add(Copy(bitmap, new Rectangle(Point.Empty, bitmap.Size)));
            }

            return first;
        }

        internal void Insert(int index, Bitmap bitmap) => _images.Insert(index, Copy(bitmap, new Rectangle(Point.Empty, bitmap.Size)));

        /// <summary>Adds an already converted image without copying it.</summary>
        internal void AddOwned(Bitmap bitmap) => _images.Add(bitmap);

        internal bool Replace(int index, Bitmap bitmap)
        {
            if ((uint)index >= (uint)_images.Count)
            {
                return false;
            }

            Bitmap old = _images[index];
            _images[index] = Copy(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            old.Dispose();
            return true;
        }

        /// <summary>Removes the image at <paramref name="index"/>, or all of them for -1 (ImageList_Remove).</summary>
        internal bool Remove(int index)
        {
            if (index == -1)
            {
                foreach (Bitmap image in _images)
                {
                    image.Dispose();
                }

                _images.Clear();
                return true;
            }

            if ((uint)index >= (uint)_images.Count)
            {
                return false;
            }

            _images[index].Dispose();
            _images.RemoveAt(index);
            return true;
        }

        /// <summary>
        ///  Draws an image (ImageList_DrawEx with ILD_TRANSPARENT), stretched to the given size; adapted to a dark
        ///  background with <paramref name="darkIcon"/> (<see cref="NTDarkIcons"/>).
        /// </summary>
        internal void Draw(Graphics g, int index, int x, int y, int width, int height, bool darkIcon = false)
        {
            Bitmap image = darkIcon ? (Bitmap)NTDarkIcons.Adapt(_images[index]) : _images[index];
            if (width <= 0 || height <= 0)
            {
                return;
            }

            if (width == image.Width && height == image.Height)
            {
                g.DrawImage(image, new Rectangle(x, y, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
                return;
            }

            using Bitmap scaled = Scale(image, new Rectangle(Point.Empty, image.Size), new Size(width, height));
            g.DrawImage(scaled, new Rectangle(x, y, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
        }

        /// <summary>Returns a copy of the image at <paramref name="index"/>.</summary>
        internal Bitmap GetBitmap(int index) => Copy(_images[index], new Rectangle(Point.Empty, _images[index].Size));

        internal NativeImageList Duplicate()
        {
            NativeImageList copy = new(ImageSize);
            foreach (Bitmap image in _images)
            {
                copy._images.Add(Copy(image, new Rectangle(Point.Empty, image.Size)));
            }

            OverlayIndexes.CopyTo(copy.OverlayIndexes, 0);
            return copy;
        }

        /// <summary>
        ///  Copies <paramref name="source"/> of <paramref name="bitmap"/> into a new 32bpp ARGB bitmap of the image
        ///  size (scaled when the sizes differ).
        /// </summary>
        private Bitmap Copy(Bitmap bitmap, Rectangle source)
        {
            Bitmap result;
            if (source.Size != ImageSize)
            {
                result = Scale(bitmap, source, ImageSize);
            }
            else
            {
                result = new(ImageSize.Width, ImageSize.Height, PixelFormat.Format32bppArgb);
                using Graphics g = Graphics.FromImage(result);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(bitmap, new Rectangle(Point.Empty, ImageSize), source, GraphicsUnit.Pixel);
            }

            if (source.Size == bitmap.Size)
            {
                NTStockGlyphs.OnCopied(bitmap, result);
            }

            return result;
        }

        /// <summary>
        ///  Scales <paramref name="source"/> of <paramref name="image"/> to <paramref name="size"/> with high quality
        ///  filtering and clamped edges (no faded border, unlike a plain DrawImage).
        /// </summary>
        internal static Bitmap Scale(Image image, Rectangle source, Size size)
        {
            // Pad the source with a copy of its edge pixels so that the filter never samples outside.
            int w = source.Width;
            int h = source.Height;
            int[] pixels = new int[w * h];
            using (Bitmap copy = new(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics c = Graphics.FromImage(copy))
                {
                    c.CompositingMode = CompositingMode.SourceCopy;
                    c.DrawImage(image, new Rectangle(0, 0, w, h), source, GraphicsUnit.Pixel);
                }

                BitmapData data = copy.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                for (int y = 0; y < h; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * w, w);
                }

                copy.UnlockBits(data);
            }

            // SDM treats what is outside the source rectangle as transparent: the padded image is drawn whole, larger
            // than the result, so that the faded border falls outside.
            int padX = Math.Max(2, (int)Math.Ceiling(2.0 * w / size.Width));
            int padY = Math.Max(2, (int)Math.Ceiling(2.0 * h / size.Height));
            int pw = w + 2 * padX;
            int ph = h + 2 * padY;
            using Bitmap padded = new(pw, ph, PixelFormat.Format32bppArgb);
            BitmapData paddedData = padded.LockBits(new Rectangle(0, 0, pw, ph), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            int[] line = new int[pw];
            for (int y = 0; y < ph; y++)
            {
                int sy = Math.Clamp(y - padY, 0, h - 1);
                for (int x = 0; x < pw; x++)
                {
                    line[x] = pixels[sy * w + Math.Clamp(x - padX, 0, w - 1)];
                }

                Marshal.Copy(line, 0, paddedData.Scan0 + y * paddedData.Stride, pw);
            }

            padded.UnlockBits(paddedData);

            Bitmap result = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
            using Graphics g = Graphics.FromImage(result);
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            float scaleX = (float)size.Width / w;
            float scaleY = (float)size.Height / h;
            g.DrawImage(padded, new RectangleF(-padX * scaleX, -padY * scaleY, pw * scaleX, ph * scaleY), new RectangleF(0, 0, pw, ph), GraphicsUnit.Pixel);
            return result;
        }

        public void Dispose()
        {
            Remove(-1);
            HIMAGELIST = 0;
        }
    }
}
