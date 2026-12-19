// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace ThemeGallery;

/// <summary>
///  <c>ThemeGallery --shots &lt;folder&gt; [--theme name] [--scale s]</c> with <c>WINFORMS_NT_PLATFORM=headless</c>:
///  for every built-in theme (or the one given), the gallery with its "Hovered" button hot and its File menu open,
///  saved as <c>&lt;folder&gt;/&lt;theme&gt;.png</c> (docs/images/theme-gallery, docs/THEME-GALLERY.md). The window,
///  its frame and its menu are composed over a plain backdrop with the soft drop shadows a desktop gives them (the
///  headless platform has no compositor to draw them). Exits with 0, or 3 when a theme was not presented.
/// </summary>
internal static class Shots
{
    private static readonly Color s_backdrop = Color.FromArgb(214, 220, 228);

    internal static int Run(string folder, IReadOnlyList<string> themes, float scale)
    {
        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("--shots needs WINFORMS_NT_PLATFORM=headless.");
            return 2;
        }

        headless.WindowScale = scale;

        // A screen larger than the page (windows are kept within the working area).
        headless.Screens = [headless.Screens[0] with { Bounds = new Rectangle(0, 0, 2560, 1600), WorkingArea = new Rectangle(0, 0, 2560, 1560) }];

        // The menu fully open, not in the middle of its fade.
        AnimationSettings.ThemeAnimationsEnabled = false;
        Directory.CreateDirectory(folder);
        int result = 0;
        foreach (string theme in themes)
        {
            Application.SetTheme(theme);
            using ShowcaseForm form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            form.Show();
            Pump(500);

            HeadlessWindow? window = headless.Windows.FirstOrDefault(w => w.Visible && w.Options.Kind is not (PlatformWindowKind.Popup or PlatformWindowKind.Tooltip));
            if (window is not null && form.HoverButton is { } hover)
            {
                Point center = hover.PointToScreen(new Point(hover.Width / 2, hover.Height / 2));
                window.MouseMove(center.X - window.Bounds.X, center.Y - window.Bounds.Y);
            }

            form.FileMenu?.ShowDropDown();
            Pump(600);
            string path = Path.Combine(folder, theme + ".png");
            if (window is null || !Save(headless, window, path))
            {
                Console.Error.WriteLine($"{theme}: nothing was presented.");
                result = 3;
            }

            form.FileMenu?.HideDropDown();
            form.Close();
            Pump(100);
        }

        return result;
    }

    private static void Pump(int milliseconds)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
    }

    /// <summary>
    ///  The window and its open popups (the menu) over the backdrop, each over its drop shadow: a blurred copy of its
    ///  shape, lower by a few pixels (the window's large and soft, the menu's smaller). The margin fits the shadow.
    /// </summary>
    private static bool Save(HeadlessPlatform headless, HeadlessWindow main, string path)
    {
        if (main.Surface is null)
        {
            return false;
        }

        float scale = main.Scale;
        Rectangle bounds = main.Bounds;
        Rectangle area = Rectangle.FromLTRB(bounds.Left - 40, bounds.Top - 32, bounds.Right + 40, bounds.Bottom + 52);
        Size size = new((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale));
        using Bitmap result = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(s_backdrop);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            IEnumerable<HeadlessWindow> popups = headless.Windows.Where(w => w.Visible && w.Surface is not null && w.Options.Kind == PlatformWindowKind.Popup);
            foreach (HeadlessWindow window in popups.Prepend(main))
            {
                Bitmap surface = window.Surface!;
                Point at = new((int)Math.Round((window.Bounds.X - area.X) * scale), (int)Math.Round((window.Bounds.Y - area.Y) * scale));
                bool isMain = window == main;
                int radius = (int)Math.Round((isMain ? 22 : 8) * scale);
                int drop = (int)Math.Round((isMain ? 10 : 3) * scale);
                using (Bitmap shadow = Shadow(surface, radius, isMain ? 0.42f : 0.28f))
                {
                    g.DrawImage(shadow, new Rectangle(at.X - radius, at.Y - radius + drop, shadow.Width, shadow.Height), new Rectangle(Point.Empty, shadow.Size), GraphicsUnit.Pixel);
                }

                g.DrawImage(surface, new Rectangle(at, surface.Size), new Rectangle(Point.Empty, surface.Size), GraphicsUnit.Pixel);
            }
        }

        result.Save(Path.GetFullPath(path), ImageFormat.Png);
        Console.WriteLine($"{path} ({size.Width}x{size.Height})");
        return true;
    }

    /// <summary>
    ///  The shadow of <paramref name="surface"/>: its alpha (the rounded corners are transparent), blurred by about
    ///  <paramref name="radius"/> pixels (three box blurs, close to a Gaussian), in black at <paramref name="opacity"/>,
    ///  on a bitmap larger by the radius on each side.
    /// </summary>
    private static Bitmap Shadow(Bitmap surface, int radius, float opacity)
    {
        int width = surface.Width + (2 * radius);
        int height = surface.Height + (2 * radius);
        float[] alpha = new float[width * height];
        int[] row = new int[surface.Width];
        BitmapData source = surface.LockBits(new Rectangle(Point.Empty, surface.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < surface.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(source.Scan0 + (y * source.Stride), row, 0, surface.Width);
                for (int x = 0; x < surface.Width; x++)
                {
                    alpha[((y + radius) * width) + x + radius] = ((row[x] >> 24) & 0xFF) / 255f;
                }
            }
        }
        finally
        {
            surface.UnlockBits(source);
        }

        int box = Math.Max(1, radius / 2);
        float[] buffer = new float[alpha.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BoxBlur(alpha, buffer, width, height, box, horizontal: true);
            BoxBlur(buffer, alpha, width, height, box, horizontal: false);
        }

        int[] pixels = new int[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = Math.Clamp((int)Math.Round(alpha[i] * opacity * 255), 0, 255) << 24;
        }

        Bitmap shadow = new(width, height, PixelFormat.Format32bppArgb);
        BitmapData target = shadow.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(pixels, y * width, target.Scan0 + (y * target.Stride), width);
            }
        }
        finally
        {
            shadow.UnlockBits(target);
        }

        return shadow;
    }

    /// <summary>A box blur of <paramref name="half"/> pixels on each side, along rows or columns (running sums).</summary>
    private static void BoxBlur(float[] from, float[] to, int width, int height, int half, bool horizontal)
    {
        int lines = horizontal ? height : width;
        int length = horizontal ? width : height;
        float scale = 1f / ((2 * half) + 1);
        for (int line = 0; line < lines; line++)
        {
            int Index(int i) => horizontal ? (line * width) + i : (i * width) + line;
            float sum = 0;
            for (int i = -half; i <= half; i++)
            {
                sum += i >= 0 && i < length ? from[Index(i)] : 0;
            }

            for (int i = 0; i < length; i++)
            {
                to[Index(i)] = sum * scale;
                int leaving = i - half;
                int entering = i + half + 1;
                sum += (entering < length ? from[Index(entering)] : 0) - (leaving >= 0 ? from[Index(leaving)] : 0);
            }
        }
    }
}
