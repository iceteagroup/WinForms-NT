// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms.Platform.Win32;

namespace System.Windows.Forms.Win32.Tests;

/// <summary>
///  WinForms-NT next to native Windows on a real desktop (CI windows-latest): the title bar of a native
///  <c>WS_OVERLAPPEDWINDOW</c> window drawn by DWM against the managed chrome of a form of the windows11-light theme.
///  The pictures are saved under screenshots/ next to the tests (uploaded by CI) for comparison.
/// </summary>
public unsafe class NativeReferenceTests
{
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
    private const int DWMWA_CAPTION_BUTTON_BOUNDS = 5;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left, Top, Right, Bottom;

        public readonly Rectangle ToRectangle() => Rectangle.FromLTRB(Left, Top, Right, Bottom);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(nint hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool UpdateWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ClientToScreen(nint hwnd, ref Point point);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint hwnd, int attribute, out NativeRect value, int size);

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPelsPerMeter, YPelsPerMeter, ClrUsed, ClrImportant;
    }

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint hdc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint hdc, ref BitmapInfoHeader info, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint hdc, nint obj);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint obj);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);

    [DllImport("gdi32.dll")]
    private static extern uint SetTextColor(nint hdc, uint color);

    [DllImport("gdi32.dll")]
    private static extern uint SetBkColor(nint hdc, uint color);

    [DllImport("gdi32.dll")]
    private static extern bool GdiFlush();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DrawTextW(nint hdc, string text, int length, ref NativeRect rect, uint format);

    internal static void RunOnSta(Action<Win32Platform> test)
    {
        ExceptionDispatchInfo? failure = null;
        Thread thread = new(() =>
        {
            try
            {
                using Win32Platform platform = TestPlatforms.Create();
                NTPlatform.Reset(platform);
                NTDispatcher.Reset();
                NTDispatcher.EnsureUIThread();
                try
                {
                    test(platform);
                }
                finally
                {
                    NTPlatform.Reset(null);
                    NTDispatcher.Reset();
                }
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)), "The test thread did not finish.");
        failure?.Throw();
    }

    internal static void Pump(int milliseconds)
    {
        long end = Environment.TickCount64 + milliseconds;
        while (Environment.TickCount64 < end)
        {
            NTDispatcher.RunOnce(TimeSpan.FromMilliseconds(10));
        }
    }

    internal static string ScreenshotDirectory
    {
        get
        {
            string directory = Path.Combine(AppContext.BaseDirectory, "screenshots");
            Directory.CreateDirectory(directory);
            return directory;
        }
    }

    /// <summary>The visible frame of a native window (without DWM's invisible resize borders), the client origin and the caption buttons.</summary>
    private static (Rectangle Frame, Point Client, Rectangle Buttons, uint Dpi) MeasureNative(nint hwnd)
    {
        Assert.Equal(0, DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out NativeRect frame, sizeof(NativeRect)));
        Point client = Point.Empty;
        ClientToScreen(hwnd, ref client);
        Rectangle buttons = DwmGetWindowAttribute(hwnd, DWMWA_CAPTION_BUTTON_BOUNDS, out NativeRect b, sizeof(NativeRect)) == 0 ? b.ToRectangle() : Rectangle.Empty;
        return (frame.ToRectangle(), client, buttons, GetDpiForWindow(hwnd));
    }

    private const string TextSample = "WinForms-NT Gallery: Hamburgefonstiv 0123 (ClearType) Wave";

    /// <summary>Segoe UI 9 pt drawn by GDI's DrawText with CLEARTYPE_QUALITY, black on white, at 100 %.</summary>
    private static Bitmap DrawNativeText(Size size)
    {
        nint dc = CreateCompatibleDC(0);
        BitmapInfoHeader header = new() { Size = Marshal.SizeOf<BitmapInfoHeader>(), Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
        nint dib = CreateDIBSection(dc, ref header, 0, out nint bits, 0, 0);
        nint font = CreateFontW(-12, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5 /* CLEARTYPE_QUALITY */, 0, "Segoe UI");
        try
        {
            nint oldBitmap = SelectObject(dc, dib);
            nint oldFont = SelectObject(dc, font);
            int[] white = Enumerable.Repeat(unchecked((int)0xFFFFFFFF), size.Width * size.Height).ToArray();
            Marshal.Copy(white, 0, bits, white.Length);
            SetTextColor(dc, 0x000000);
            SetBkColor(dc, 0xFFFFFF);
            NativeRect rect = new() { Left = 4, Top = 4, Right = size.Width, Bottom = size.Height };
            DrawTextW(dc, TextSample, -1, ref rect, 0x0800 /* DT_NOPREFIX */ | 0x0020 /* DT_SINGLELINE */);
            GdiFlush();
            int[] pixels = new int[size.Width * size.Height];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            Bitmap bitmap = new(size.Width, size.Height);
            for (int y = 0; y < size.Height; y++)
            {
                for (int x = 0; x < size.Width; x++)
                {
                    bitmap.SetPixel(x, y, Color.FromArgb(255, Color.FromArgb(pixels[(y * size.Width) + x])));
                }
            }

            SelectObject(dc, oldFont);
            SelectObject(dc, oldBitmap);
            return bitmap;
        }
        finally
        {
            DeleteObject(font);
            DeleteObject(dib);
            DeleteDC(dc);
        }
    }

    private static (long Ink, int Colored, Rectangle Bounds) Analyze(Bitmap b)
    {
        long ink = 0;
        int colored = 0;
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = 0; y < b.Height; y++)
        {
            for (int x = 0; x < b.Width; x++)
            {
                Color c = b.GetPixel(x, y);
                int d = (255 - c.R) + (255 - c.G) + (255 - c.B);
                if (d > 0)
                {
                    ink += d;
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }

                colored += Math.Abs(c.R - c.B) > 24 ? 1 : 0;
            }
        }

        return (ink, colored, right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1));
    }

    /// <summary>
    ///  Segoe UI 9 pt at 100 %: GDI's ClearType DrawText next to WinForms-NT's TextRenderer with ClearType
    ///  (NTTextRendering, SDM's subpixel rendering), saved as native-text.png / winforms-nt-text.png and side by side,
    ///  4x (native-text-compare.png), with the ink, the colored pixels and the extent of both in native-text.txt; also
    ///  with DirectWrite's enhanced contrast (winforms-nt-text-enhanced-contrast.png: the windows11 themes leave it off,
    ///  GDI does not apply it).
    /// </summary>
    [WindowsFact]
    public void ClearTypeText_NextToGdi()
    {
        RunOnSta(platform =>
        {
            Application.SetTheme("windows11-light");
            NTTextSmoothing desktop = ((IPlatformTextSmoothing)platform).TextSmoothing;
            Size size = new(420, 24);
            using Bitmap native = DrawNativeText(size);
            using Bitmap ours = new(size.Width, size.Height);
            bool? saved = NTTextRendering.ClearTypeOverride;
            NTTextRendering.ClearTypeOverride = true;
            try
            {
                using Graphics g = Graphics.FromImage(ours);
                g.Clear(Color.White);
                using Font font = new("Segoe UI", 9f);
                TextRenderer.DrawText(g, TextSample, font, new Point(4, 4), Color.Black, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            finally
            {
                NTTextRendering.ClearTypeOverride = saved;
            }

            // The same with DirectWrite's enhanced contrast (Text.EnhancedContrast 100), which the windows11 themes leave
            // off: GDI's DrawText has none.
            using Bitmap plain = new(size.Width, size.Height);
            Application.SetTheme(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                """{ "name": "windows11-contrast", "base": "windows11-light", "metrics": { "Text.EnhancedContrast": 100 } }""")));
            NTTextRendering.ClearTypeOverride = true;
            try
            {
                using Graphics g = Graphics.FromImage(plain);
                g.Clear(Color.White);
                using Font font = new("Segoe UI", 9f);
                TextRenderer.DrawText(g, TextSample, font, new Point(4, 4), Color.Black, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            finally
            {
                NTTextRendering.ClearTypeOverride = saved;
                Application.SetTheme("windows11-light");
            }

            native.Save(Path.Combine(ScreenshotDirectory, "native-text.png"), ImageFormat.Png);
            plain.Save(Path.Combine(ScreenshotDirectory, "winforms-nt-text-enhanced-contrast.png"), ImageFormat.Png);
            ours.Save(Path.Combine(ScreenshotDirectory, "winforms-nt-text.png"), ImageFormat.Png);
            using (Bitmap compare = new(size.Width * 4, size.Height * 8 + 4))
            {
                using Graphics g = Graphics.FromImage(compare);
                g.Clear(Color.Magenta);
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                g.DrawImage(native, new Rectangle(0, 0, size.Width * 4, size.Height * 4));
                g.DrawImage(ours, new Rectangle(0, size.Height * 4 + 4, size.Width * 4, size.Height * 4));
                compare.Save(Path.Combine(ScreenshotDirectory, "native-text-compare.png"), ImageFormat.Png);
            }

            var n = Analyze(native);
            var o = Analyze(ours);
            var p = Analyze(plain);
            string report = $"desktop {desktop}; GDI ClearType: ink {n.Ink}, colored {n.Colored}, extent {n.Bounds}; WinForms-NT (enhanced contrast {NTTextRendering.EnhancedContrast(desktop.ClearType ? desktop : NTTextSmoothing.WindowsDefault):F2}): ink {o.Ink}, colored {o.Colored}, extent {o.Bounds}; ink ratio {o.Ink / (double)Math.Max(1, n.Ink):F2}; "
                + $"with enhanced contrast: ink {p.Ink}, ratio {p.Ink / (double)Math.Max(1, n.Ink):F2}";
            Console.WriteLine(report);
            File.WriteAllText(Path.Combine(ScreenshotDirectory, "native-text.txt"), report);
            Assert.True(o.Colored > 0, report);
            Assert.InRange(o.Ink / (double)Math.Max(1, n.Ink), 0.6, 1.6);
            Assert.InRange(o.Bounds.Width - n.Bounds.Width, -12, 12);
        });
    }

    [WindowsFact]
    public void Windows11Caption_IsAsTallAsTheNativeCaption()
    {
        RunOnSta(platform =>
        {
            Application.SetTheme("windows11-light");
            nint native = CreateWindowExW(0, "STATIC", "Native", WS_OVERLAPPEDWINDOW, 100, 100, 420, 200, 0, 0, 0, 0);
            Assert.NotEqual(0, native);
            try
            {
                ShowWindow(native, 4 /* SW_SHOWNOACTIVATE */);
                UpdateWindow(native);
                using Form form = new() { Text = "WinForms-NT", StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(100, 340, 420, 200), BackColor = Color.White };
                form.Show();
                Pump(600);

                (Rectangle frame, Point client, Rectangle buttons, uint dpi) = MeasureNative(native);
                int nativeTop = client.Y - frame.Top;
                int nativeLeft = client.X - frame.Left;

                // The managed chrome, in device pixels of the same monitor.
                float scale = dpi / 96f;
                Rectangle ourFrame = NTFormChrome.GetFrame(form);
                Point ourClient = form.PointToScreen(Point.Empty);
                int ourTop = (int)MathF.Round((ourClient.Y - form.Top - ourFrame.Y) * scale);
                int ourLeft = (int)MathF.Round((ourClient.X - form.Left - ourFrame.X) * scale);
                Rectangle close = NTFormChrome.GetButtons(form).Single(p => p.Part == NTFormChrome.Part.Close).Bounds;
                string report = $"dpi {dpi}: native caption {nativeTop} (frame {frame}, client {client}, left border {nativeLeft}, caption buttons {buttons}); "
                    + $"WinForms-NT {ourTop} (left border {ourLeft}, close button {close})";
                Console.WriteLine(report);
                File.WriteAllText(Path.Combine(ScreenshotDirectory, "native-caption.txt"), report);

                Rectangle shot = Rectangle.FromLTRB(frame.Left - 8, frame.Top - 8, frame.Right + 8, form.Bounds.Bottom + 8);
                using (Bitmap? both = platform.CaptureScreen(new Rectangle((int)(shot.X / scale), (int)(shot.Y / scale), (int)(shot.Width / scale), (int)(shot.Height / scale))))
                {
                    both?.Save(Path.Combine(ScreenshotDirectory, "native-caption.png"), ImageFormat.Png);
                }

                // Exact at whole scales. At 125 %, 150 % and 175 % Windows' height is not a whole number of logical pixels
                // (38 device pixels are 30.4), and a form keeps its logical client size at every scale (DpiChangeTests):
                // within a device pixel there.
                bool whole = scale == MathF.Floor(scale);
                Assert.True(whole ? nativeTop == ourTop : Math.Abs(nativeTop - ourTop) <= 1, report);
                Assert.True(nativeLeft == ourLeft, report);
                if (!buttons.IsEmpty && buttons.Height > 0)
                {
                    // DWM's caption button area: as tall as ours (it may include the border row above the buttons).
                    Assert.True(Math.Abs(buttons.Height - (int)MathF.Round(close.Height * scale)) <= 1, report);
                }
            }
            finally
            {
                DestroyWindow(native);
            }
        });
    }

    /// <summary>
    ///  A maximized native window keeps its non-client height and is placed SM_CYSIZEFRAME + SM_CXPADDEDBORDER above
    ///  the work area, so its caption is shorter (23 pixels at 100 %: Window.MaximizedCaptionHeight 22 + the border row
    ///  of the windows11 themes). Measures the client top of a maximized WS_OVERLAPPEDWINDOW and of a maximized form
    ///  below the top of the work area (native-caption-maximized.txt, the top strips as native-caption-maximized.png and
    ///  winforms-nt-caption-maximized.png).
    /// </summary>
    [WindowsFact]
    public void Windows11Caption_Maximized_IsAsTallAsTheNativeMaximizedCaption()
    {
        RunOnSta(platform =>
        {
            Application.SetTheme("windows11-light");
            nint native = CreateWindowExW(0, "STATIC", "Native", WS_OVERLAPPEDWINDOW, 100, 100, 420, 200, 0, 0, 0, 0);
            Assert.NotEqual(0, native);
            int nativeTop;
            int nativeButtonsBottom;
            Rectangle nativeButtons;
            uint dpi;
            Rectangle work;
            try
            {
                ShowWindow(native, 3 /* SW_MAXIMIZE */);
                UpdateWindow(native);
                Pump(800);
                (Rectangle _, Point client, Rectangle buttons, uint d) = MeasureNative(native);
                MonitorInfo info = new() { Size = Marshal.SizeOf<MonitorInfo>() };
                Assert.True(GetMonitorInfoW(MonitorFromWindow(native, 2 /* MONITOR_DEFAULTTONEAREST */), ref info));
                work = info.Work.ToRectangle();
                nativeTop = client.Y - work.Top;
                nativeButtons = buttons;
                // The caption button bounds are in window coordinates, and a maximized window starts its frame above the
                // working area: where the buttons end below the top of the working area.
                Assert.True(GetWindowRect(native, out NativeRect window));
                nativeButtonsBottom = buttons.Bottom + window.ToRectangle().Top - work.Top;
                dpi = d;
                float s = dpi / 96f;
                using Bitmap? strip = platform.CaptureScreen(new Rectangle((int)(work.X / s), (int)(work.Y / s), (int)(work.Width / s), 48));
                strip?.Save(Path.Combine(ScreenshotDirectory, "native-caption-maximized.png"), ImageFormat.Png);
            }
            finally
            {
                DestroyWindow(native);
            }

            float scale = dpi / 96f;
            // On the native window's monitor (with several monitors, a form placed by Windows may open on another one, at
            // another scale).
            using Form form = new()
            {
                Text = "WinForms-NT",
                BackColor = Color.White,
                StartPosition = FormStartPosition.Manual,
                Bounds = new Rectangle((int)(work.X / scale) + 100, (int)(work.Y / scale) + 100, 420, 200),
            };
            form.Show();
            form.WindowState = FormWindowState.Maximized;
            Pump(800);
            Rectangle area = Screen.FromControl(form).WorkingArea;
            int ourTop = (int)MathF.Round((form.PointToScreen(Point.Empty).Y - area.Top) * scale);
            Rectangle close = NTFormChrome.GetButtons(form).Single(p => p.Part == NTFormChrome.Part.Close).Bounds;
            using (Bitmap? strip = platform.CaptureScreen(new Rectangle(area.X, area.Y, area.Width, 48)))
            {
                strip?.Save(Path.Combine(ScreenshotDirectory, "winforms-nt-caption-maximized.png"), ImageFormat.Png);
            }

            string report = $"dpi {dpi}: native maximized client top {nativeTop} below the work area {work} (caption buttons {nativeButtons}); "
                + $"WinForms-NT {ourTop} (close button {close}, padding {NTFormChrome.GetPadding(form)})";
            Console.WriteLine(report);
            File.WriteAllText(Path.Combine(ScreenshotDirectory, "native-caption-maximized.txt"), report);
            Assert.True(nativeTop == ourTop, report);
            if (!nativeButtons.IsEmpty && nativeButtons.Height > 0)
            {
                int ourButtonsBottom = (int)MathF.Round((form.Top + close.Bottom - area.Top) * scale);
                Assert.True(Math.Abs(nativeButtonsBottom - ourButtonsBottom) <= 1, $"{report}; buttons end {nativeButtonsBottom} below the work area, ours {ourButtonsBottom}");
            }
        });
    }
}
