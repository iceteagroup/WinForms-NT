// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Headless;

namespace Gallery;

/// <summary>
///  <c>Gallery --shot &lt;png&gt; [--scale s] [--mdi [max]]</c> with <c>WINFORMS_NT_PLATFORM=headless</c>: renders the
///  windows of the Gallery (or of its MDI demo, with a maximized child with <c>max</c>) at the device scale
///  <c>s</c> and saves them composed over a checkered "desktop", so that transparent pixels inside a window show
///  (docs/images, and before/after pictures of chrome changes). Exits with 0, or 3 when nothing was presented.
/// </summary>
internal static class Shots
{
    internal static void Configure(string[] args)
    {
        int scale = Array.IndexOf(args, "--scale");
        if (scale >= 0 && scale + 1 < args.Length && Application.Platform is HeadlessPlatform headless
            && float.TryParse(args[scale + 1], System.Globalization.CultureInfo.InvariantCulture, out float value))
        {
            headless.WindowScale = value;
        }
    }

    internal static void Run(MainForm form, string path, bool mdi, bool maximize)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(40, 40);
        form.Shown += (s, e) =>
        {
            if (mdi)
            {
                form.ShowMdiDemo();
            }

            System.Windows.Forms.Timer delay = new() { Interval = 600 };
            delay.Tick += (_, _) =>
            {
                delay.Stop();
                if (maximize && Application.OpenForms.OfType<MdiDemo>().FirstOrDefault()?.ActiveMdiChild is { } child)
                {
                    child.WindowState = FormWindowState.Maximized;
                }

                System.Windows.Forms.Timer settle = new() { Interval = 300 };
                settle.Tick += (_, _) =>
                {
                    settle.Stop();
                    Smoke.SetExitCode(Save(path, mdi) ? 0 : 3);
                    foreach (Form open in Application.OpenForms.Cast<Form>().ToArray())
                    {
                        open.Close();
                    }
                };
                settle.Start();
            };
            delay.Start();
        };
    }

    private static bool Save(string path, bool mdi)
    {
        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("--shot needs WINFORMS_NT_PLATFORM=headless.");
            return false;
        }

        HeadlessWindow[] windows = [.. headless.Windows.Where(w => w.Visible && w.Surface is not null
            && w.Options.Kind is not (System.Windows.Forms.Platform.PlatformWindowKind.Popup or System.Windows.Forms.Platform.PlatformWindowKind.Tooltip))];
        if (windows.Length == 0)
        {
            return false;
        }

        // The area: the MDI demo (with what is below it), or the main form; a margin of desktop around it.
        HeadlessWindow focus = mdi ? windows[^1] : windows[0];
        float scale = focus.Scale;
        Rectangle area = Rectangle.Inflate(focus.Bounds, 16, 16);
        Size size = new((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale));
        using Bitmap result = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            // A checkered desktop: transparent pixels inside a window show as squares.
            using (HatchBrush desktop = new(HatchStyle.LargeCheckerBoard, Color.FromArgb(255, 200, 120, 200), Color.FromArgb(255, 120, 200, 160)))
            {
                g.FillRectangle(desktop, 0, 0, size.Width, size.Height);
            }

            g.CompositingMode = CompositingMode.SourceOver;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            foreach (HeadlessWindow window in windows)
            {
                Bitmap surface = window.Surface!;
                Point at = new((int)Math.Round((window.Bounds.X - area.X) * scale), (int)Math.Round((window.Bounds.Y - area.Y) * scale));
                g.DrawImage(surface, new Rectangle(at, surface.Size), new Rectangle(Point.Empty, surface.Size), GraphicsUnit.Pixel);
            }
        }

        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        result.Save(fullPath, ImageFormat.Png);
        Console.WriteLine($"Screenshot: {fullPath} ({size.Width}x{size.Height}, scale {scale})");
        return true;
    }
}
