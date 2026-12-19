// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Win32;
using System.Windows.Forms.Platform.X11;

namespace Gallery;

/// <summary>
///  <c>Gallery --smoke &lt;png&gt;</c>: an unattended check of the platform backend for CI. It shows the main form,
///  opens the File menu, takes a screenshot through the platform (the screen as the Win32 or X11 backend presented it,
///  or the managed surfaces on other backends), checks that the form and the menu are in it, saves it and exits with 0
///  (2 when a check fails, 3 when no screenshot could be taken, 4 on a timeout).
/// </summary>
internal static class Smoke
{
    internal static int ExitCode { get; private set; }

    internal static void SetExitCode(int code) => ExitCode = code;

    internal static void Run(MainForm form, string path)
    {
        // Never hang a CI job.
        System.Threading.Timer? watchdog = null;
        watchdog = new System.Threading.Timer(_ =>
        {
            Console.Error.WriteLine("Smoke test: timeout");
            Environment.Exit(4);
        }, null, TimeSpan.FromSeconds(90), Timeout.InfiniteTimeSpan);

        form.Shown += (s, e) =>
        {
            Log($"Platform: {Application.Platform.Name}");
            Log($"Native window handle: 0x{form.GetNativeWindowHandle():X}");
            Log($"Screens: {string.Join("; ", Screen.AllScreens.Select(sc => $"{sc.DeviceName} {sc.Bounds} work {sc.WorkingArea}"))}");
            form.Activate();
            form.FileMenu.ShowDropDown();
            System.Windows.Forms.Timer delay = new() { Interval = 1500 };
            delay.Tick += (_, _) =>
            {
                delay.Stop();
                try
                {
                    ExitCode = Capture(form, path);
                }
                catch (Exception ex)
                {
                    Log($"Smoke test failed: {ex}");
                    ExitCode = 3;
                }

                form.FileMenu.HideDropDown();
                form.Close();
                watchdog?.Dispose();
            };
            delay.Start();
        };
    }

    private static int Capture(MainForm form, string path)
    {
        ToolStripDropDown dropDown = form.FileMenu.DropDown;
        if (!dropDown.Visible)
        {
            Log("The File menu did not open.");
            return 2;
        }

        Rectangle menuBounds = dropDown.Bounds;
        Rectangle area = Rectangle.Union(form.Bounds, menuBounds);
        Log($"Form {form.Bounds}, menu {menuBounds}, menu window 0x{dropDown.GetNativeWindowHandle():X}");

        Bitmap? shot = null;
        string source;
        if (Application.Platform is Win32Platform win32)
        {
            // What is on the screen: the layered/BitBlt presenting of the backend, the menu popup above the form.
            shot = win32.CaptureScreen(area);
            source = "screen (Win32 BitBlt with CAPTUREBLT)";
            if (shot is null || !Check(shot, form, menuBounds, area, out _))
            {
                Log($"The screen capture is not usable ({(shot is null ? "none" : Why(shot, form, menuBounds, area))}); composing the window surfaces of the backend instead.");
                shot?.Dispose();
                shot = Compose(area, [(form, win32.CaptureSurface(form.GetNativeWindowHandle())), (dropDown, win32.CaptureSurface(dropDown.GetNativeWindowHandle()))]);
                source = "window DIB sections (Win32)";
            }
        }
        else if (Application.Platform is X11Platform x11)
        {
            // What the X server shows: the surfaces put by the backend, the menu popup above the form.
            shot = x11.CaptureScreen(area);
            source = "screen (X11 XGetImage of the root window)";
            if (shot is null || !Check(shot, form, menuBounds, area, out _))
            {
                Log($"The screen capture is not usable ({(shot is null ? "none" : Why(shot, form, menuBounds, area))}); composing the managed surfaces instead.");
                shot?.Dispose();
                shot = Compose(area, [(form, Draw(form)), (dropDown, Draw(dropDown))]);
                source = "managed surfaces (DrawToBitmap)";
            }
        }
        else
        {
            shot = Compose(area, [(form, Draw(form)), (dropDown, Draw(dropDown))]);
            source = "managed surfaces (DrawToBitmap)";
        }

        if (shot is null)
        {
            Log("No screenshot.");
            return 3;
        }

        using (shot)
        {
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            shot.Save(fullPath, ImageFormat.Png);
            Log($"Screenshot ({source}): {fullPath}");
            bool ok = Check(shot, form, menuBounds, area, out string result);
            Log(result);
            return ok ? 0 : 2;
        }
    }

    /// <summary>
    ///  <c>Gallery --smoke-mdi &lt;png&gt;</c>: opens the MDI demo, saves the surface of its window as the backend
    ///  presented it (Win32: the DIB section; elsewhere the managed drawing) with the children floating, then with the
    ///  active child maximized (<c>-maximized</c> before the extension), and checks that no pixel inside the visible frame
    ///  of the container is transparent (the margins of the children used to punch holes through the window). Exits
    ///  with 0, 2 when a check fails, 3 when no picture could be taken.
    /// </summary>
    internal static void RunMdi(MainForm form, string path)
    {
        System.Threading.Timer? watchdog = new(_ =>
        {
            Console.Error.WriteLine("Smoke test: timeout");
            Environment.Exit(4);
        }, null, TimeSpan.FromSeconds(90), Timeout.InfiniteTimeSpan);

        form.Shown += (s, e) => form.BeginInvoke(() =>
        {
            form.ShowMdiDemo();
            int step = 0;
            System.Windows.Forms.Timer delay = new() { Interval = 1200 };
            delay.Tick += (_, _) =>
            {
                Form? demo = Application.OpenForms.OfType<MdiDemo>().FirstOrDefault();
                try
                {
                    if (demo is null)
                    {
                        Log("The MDI demo did not open.");
                        ExitCode = 3;
                        step = 2;
                    }
                    else if (step == 0)
                    {
                        ExitCode = Math.Max(ExitCode, CaptureMdi(demo, path));
                        demo.ActiveMdiChild!.WindowState = FormWindowState.Maximized;
                        step = 1;
                        return;
                    }
                    else
                    {
                        ExitCode = Math.Max(ExitCode, CaptureMdi(demo, Path.ChangeExtension(path, null) + "-maximized" + Path.GetExtension(path)));
                        step = 2;
                    }
                }
                catch (Exception ex)
                {
                    Log($"Smoke test failed: {ex}");
                    ExitCode = 3;
                    step = 2;
                }

                delay.Stop();
                watchdog?.Dispose();
                form.Close();
            };
            delay.Start();
        });
    }

    private static int CaptureMdi(Form demo, string path)
    {
        Bitmap? shot = Application.Platform is Win32Platform win32 ? win32.CaptureSurface(demo.GetNativeWindowHandle()) : Draw(demo);
        if (shot is null)
        {
            Log("No picture of the MDI demo.");
            return 3;
        }

        using (shot)
        {
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            shot.Save(fullPath, ImageFormat.Png);

            // The visible frame of the container: the invisible margin (7 pixels, 8 maximized) at the sides and bottom,
            // the corners left out (rounded by the theme).
            float scale = shot.Width / (float)demo.Width;
            int margin = (int)Math.Ceiling((demo.WindowState == FormWindowState.Maximized ? 8 : 7) * scale) + 1;
            int corner = (int)Math.Ceiling(12 * scale);
            int holes = 0;
            for (int y = 1; y < shot.Height - margin; y++)
            {
                for (int x = margin; x < shot.Width - margin; x++)
                {
                    bool inCorner = (x < margin + corner || x >= shot.Width - margin - corner) && (y < corner || y >= shot.Height - margin - corner);
                    if (!inCorner && shot.GetPixel(x, y).A < 255)
                    {
                        holes++;
                    }
                }
            }

            Log($"MDI picture {fullPath} ({shot.Width}x{shot.Height}): {holes} transparent pixels inside the frame: {(holes == 0 ? "PASSED" : "FAILED")}");
            return holes == 0 ? 0 : 2;
        }
    }

    /// <summary>
    ///  <c>Gallery --media-smoke &lt;png&gt;</c>: opens the media demo, plays the color bars clip with the platform's media
    ///  backend (Media Foundation on Win32, GStreamer on X11 and SDL3 on Linux, AVFoundation on AppKit), pauses after
    ///  0.4 s, takes a picture of the demo window through the platform (the screen on Win32 and X11, the managed surface
    ///  elsewhere) and checks the SMPTE bars in the video. Exits with 0, 2 when the bars are not there, 3 when the media
    ///  failed or no picture could be taken, 4 on a timeout.
    /// </summary>
    internal static void RunMedia(MainForm form, string path)
    {
        System.Threading.Timer? watchdog = new(_ =>
        {
            Console.Error.WriteLine("Media smoke test: timeout");
            Environment.Exit(4);
        }, null, TimeSpan.FromSeconds(90), Timeout.InfiniteTimeSpan);

        form.Shown += (s, e) => form.BeginInvoke(() =>
        {
            MediaDemo demo = form.ShowMediaDemo();
            MediaPlayer player = demo.VideoView.Player;
            Log($"Platform: {Application.Platform.Name}, media backend: {PlatformMediaPlayback.Current.Name}");
            player.MediaOpened += (_, _) => player.Play();
            int step = 0;
            System.Windows.Forms.Timer poll = new() { Interval = 100 };
            poll.Tick += (_, _) =>
            {
                if (player.State == MediaPlayerState.Failed)
                {
                    Log($"Media smoke test: the media failed: {player.LastError}");
                    Finish(3);
                    return;
                }

                if (step == 0 && player.Position > TimeSpan.FromSeconds(0.4))
                {
                    player.Pause();
                    step = 1;
                    poll.Interval = 600;
                    return;
                }

                if (step == 1)
                {
                    try
                    {
                        Finish(CaptureMedia(demo, path));
                    }
                    catch (Exception ex)
                    {
                        Log($"Media smoke test failed: {ex}");
                        Finish(3);
                    }
                }
            };
            poll.Start();

            void Finish(int code)
            {
                poll.Stop();
                ExitCode = code;
                watchdog?.Dispose();
                demo.Close();
                form.Close();
            }
        });
    }

    private static int CaptureMedia(MediaDemo demo, string path)
    {
        Rectangle area = demo.Bounds;
        Bitmap? shot = null;
        if (Application.Platform is Win32Platform win32)
        {
            shot = win32.CaptureScreen(area) ?? win32.CaptureSurface(demo.GetNativeWindowHandle());
        }
        else if (Application.Platform is X11Platform x11)
        {
            shot = x11.CaptureScreen(area);
        }

        string source = shot is null ? "managed surface (DrawToBitmap)" : "screen";
        shot ??= Draw(demo);
        if (shot is null)
        {
            Log("No picture of the media demo.");
            return 3;
        }

        using (shot)
        {
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            shot.Save(fullPath, ImageFormat.Png);

            // The bars in the video: points of the 160 x 120 frame mapped into the view, then into the picture.
            MediaPlayerView view = demo.VideoView;
            Rectangle video = view.NTVideoBounds;
            Point viewOrigin = view.PointToScreen(Point.Empty);
            float scale = shot.Width / (float)area.Width;
            Color At(int fx, int fy)
            {
                int x = viewOrigin.X - area.X + video.X + (fx * video.Width / 160);
                int y = viewOrigin.Y - area.Y + video.Y + (fy * video.Height / 120);
                return shot.GetPixel(Math.Clamp((int)(x * scale), 0, shot.Width - 1), Math.Clamp((int)(y * scale), 0, shot.Height - 1));
            }

            static bool Near(Color c, int r, int g, int b) => Math.Abs(c.R - r) <= 40 && Math.Abs(c.G - g) <= 40 && Math.Abs(c.B - b) <= 40;
            Color white = At(11, 30), yellow = At(34, 30), green = At(80, 30), blue = At(148, 30);
            bool ok = Near(white, 255, 255, 255) && Near(yellow, 255, 255, 0) && Near(green, 0, 255, 0) && Near(blue, 0, 0, 255);
            Log($"Media picture ({source}) {fullPath}: video {video} in the view, white {white}, yellow {yellow}, green {green}, blue {blue}: {(ok ? "PASSED" : "FAILED")}");
            return ok ? 0 : 2;
        }
    }

    private static string Why(Bitmap shot, MainForm form, Rectangle menuBounds, Rectangle area)
    {
        Check(shot, form, menuBounds, area, out string why);
        return why;
    }

    /// <summary>The blue header of the form and the text of the menu must be visible.</summary>
    private static bool Check(Bitmap shot, MainForm form, Rectangle menuBounds, Rectangle area, out string result)
    {
        // A screen capture is in device pixels.
        float scale = shot.Width / (float)area.Width;
        Rectangle Scaled(Rectangle r) => Rectangle.FromLTRB((int)(r.Left * scale), (int)(r.Top * scale), (int)(r.Right * scale), (int)(r.Bottom * scale));
        Rectangle formArea = Scaled(new(form.Left - area.X, form.Top - area.Y, form.Width, form.Height));
        Rectangle menuArea = Scaled(new(menuBounds.X - area.X, menuBounds.Y - area.Y, menuBounds.Width, menuBounds.Height));
        int header = 0;
        for (int y = Math.Max(0, formArea.Top); y < Math.Min(shot.Height, formArea.Bottom); y += 2)
        {
            for (int x = Math.Max(0, formArea.Left); x < Math.Min(shot.Width, formArea.Right); x += 2)
            {
                Color c = shot.GetPixel(x, y);
                if (Math.Abs(c.R - 0) < 24 && Math.Abs(c.G - 120) < 24 && Math.Abs(c.B - 215) < 24)
                {
                    header++;
                }
            }
        }

        HashSet<int> menuColors = [];
        for (int y = Math.Max(0, menuArea.Top); y < Math.Min(shot.Height, menuArea.Bottom); y++)
        {
            for (int x = Math.Max(0, menuArea.Left); x < Math.Min(shot.Width, menuArea.Right); x++)
            {
                menuColors.Add(shot.GetPixel(x, y).ToArgb());
            }
        }

        bool ok = header > 1000 && menuColors.Count > 3;
        result = $"Check: {header} header pixels (> 1000), {menuColors.Count} colors in the menu (> 3): {(ok ? "PASSED" : "FAILED")}";
        return ok;
    }

    private static Bitmap? Draw(Control control)
    {
        Bitmap bitmap = new(Math.Max(1, control.Width), Math.Max(1, control.Height));
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        return bitmap;
    }

    /// <summary>The pictures of the windows at their screen positions, in z-order (the first at the bottom).</summary>
    private static Bitmap? Compose(Rectangle area, (Control Control, Bitmap? Image)[] windows)
    {
        if (windows.All(w => w.Image is null))
        {
            return null;
        }

        Bitmap result = new(area.Width, area.Height);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(Color.White);
            foreach ((Control control, Bitmap? image) in windows)
            {
                if (image is null)
                {
                    continue;
                }

                // Surfaces are in device pixels: draw them at the logical size of the window.
                g.DrawImage(image, new Rectangle(control.Left - area.X, control.Top - area.Y, control.Width, control.Height));
                image.Dispose();
            }
        }

        return result;
    }

    private static void Log(string text) => Console.WriteLine(text);
}
