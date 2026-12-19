// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace ThemeBuilder;

/// <summary>
///  <c>ThemeBuilder --shots &lt;folder&gt;</c> with <c>WINFORMS_NT_PLATFORM=headless</c>: the builder editing a few
///  themes (a new theme, a purple accent on react-light, a dark theme with rounded shapes...), each on another page of
///  the editor and the preview, saved as PNG files (docs/THEME-BUILDER.md). Exits with 0, or 3 when nothing was presented.
/// </summary>
internal static class Shots
{
    private static readonly (string File, string Theme, int EditorTab, int PreviewTab, bool Menu)[] s_scenes =
    [
        ("new-theme", """{ "name": "my-theme", "base": "windows11-light" }""", 0, 0, false),
        ("violet-react", """
            { "name": "violet", "base": "react-light",
              "info": { "DisplayName": "Violet" },
              "palette": { "Accent": "#7C3AED", "AccentDark": "#5B21B6", "AccentLight": "#EDE9FE", "AccentHover": "#F5F3FF",
                "Highlight": "@Accent", "HotTrack": "@Accent", "MenuHighlight": "@Accent", "Button.DefaultFace": "@Accent",
                "Button.DefaultBorder": "@Accent", "Check.CheckedFill": "@Accent", "Check.CheckedBorder": "@Accent" },
              "metrics": { "Window.CornerRadius": 12, "Menu.CornerRadius": 10 } }
            """, 1, 1, false),
        ("ocean-dark", """
            { "name": "ocean", "base": "windows11-dark",
              "info": { "DisplayName": "Ocean" },
              "palette": { "Control": "#0F1E2E", "Window": "#13263A", "Accent": "#38BDF8", "AccentDark": "#7DD3FC",
                "AccentLight": "#164E63", "AccentHover": "#123247", "Highlight": "#0E7490", "Window.Caption.Back": "#0B1724",
                "Window.Caption.BackInactive": "#0F1E2E" },
              "metrics": { "Window.CornerRadius": 10 } }
            """, 5, 2, true),
        ("forest-gnome", """
            { "name": "forest", "base": "gnome-light",
              "palette": { "Accent": "#2F855A", "Highlight": "@Accent", "Button.DefaultFace": "@Accent" } }
            """, 8, 3, false),
        ("glossy-images", """
            { "name": "glossy", "base": "windows11-light",
              "images": { "glossy-button": "{IMAGE}" },
              "parts": { "BUTTON/1/1, BUTTON/1/5": { "image": "glossy-button", "imageMargins": [6, 6, 6, 6], "fill": null, "border": null, "radius": 0 } },
              "metrics": { "Window.CornerRadius": 8 } }
            """, 6, 0, false),
        ("sand-contrast", """
            { "name": "sand", "base": "bootstrap-light",
              "palette": { "Control": "#F3EBDD", "Window": "#FFFBF3", "ControlText": "#3D3427", "GrayText": "#C9BBA4",
                "Accent": "#D08C2B", "Highlight": "#F2C77B", "HighlightText": "#FFFFFF", "Button.DefaultFace": "@Accent" } }
            """, 0, 4, false),
    ];

    internal static int Run(string folder)
    {
        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("--shots needs WINFORMS_NT_PLATFORM=headless.");
            return 2;
        }

        headless.Screens = [headless.Screens[0] with { Bounds = new Rectangle(0, 0, 2560, 1600), WorkingArea = new Rectangle(0, 0, 2560, 1560) }];
        AnimationSettings.ThemeAnimationsEnabled = false;
        Directory.CreateDirectory(folder);
        int result = 0;
        using MainForm form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), Size = new Size(1400, 900) };
        form.Show();
        Pump(500);
        foreach ((string file, string theme, int editorTab, int previewTab, bool menu) in s_scenes)
        {
            form.Document.Load(theme.Replace("{IMAGE}", GlossyButton(), StringComparison.Ordinal));
            form.EditorTabs.SelectedIndex = editorTab;
            form.Preview.Tabs.SelectedIndex = previewTab;
            Pump(900);
            if (menu)
            {
                form.Preview.FileMenu?.ShowDropDown();
                Pump(400);
            }

            HeadlessWindow? window = headless.Windows.FirstOrDefault(w => w.Visible && w.Options.Kind is not (PlatformWindowKind.Popup or PlatformWindowKind.Tooltip));
            string path = Path.Combine(folder, file + ".png");
            if (window is null || !Save(headless, window, path))
            {
                Console.Error.WriteLine($"{file}: nothing was presented.");
                result = 3;
            }

            form.Preview.FileMenu?.HideDropDown();
        }

        return result;
    }

    /// <summary>A 9-slice button face: a rounded rectangle with a vertical gradient and a light top edge, as base64 PNG.</summary>
    private static string GlossyButton()
    {
        using Bitmap bitmap = new(24, 24, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using System.Drawing.Drawing2D.GraphicsPath path = new();
            const int r = 10;
            path.AddArc(0, 0, r, r, 180, 90);
            path.AddArc(23 - r, 0, r, r, 270, 90);
            path.AddArc(23 - r, 23 - r, r, r, 0, 90);
            path.AddArc(0, 23 - r, r, r, 90, 90);
            path.CloseFigure();
            using System.Drawing.Drawing2D.LinearGradientBrush fill = new(new Rectangle(0, 0, 24, 24), Color.FromArgb(253, 253, 255), Color.FromArgb(214, 224, 240), 90f);
            g.FillPath(fill, path);
            using Pen border = new(Color.FromArgb(150, 168, 196));
            g.DrawPath(border, path);
        }

        using MemoryStream png = new();
        bitmap.Save(png, ImageFormat.Png);
        return Convert.ToBase64String(png.ToArray());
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

    /// <summary>The window and its open popups over a plain backdrop.</summary>
    private static bool Save(HeadlessPlatform headless, HeadlessWindow main, string path)
    {
        if (main.Surface is null)
        {
            return false;
        }

        float scale = main.Scale;
        Rectangle area = Rectangle.Inflate(main.Bounds, 16, 16);
        using Bitmap result = new((int)Math.Ceiling(area.Width * scale), (int)Math.Ceiling(area.Height * scale), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(result))
        {
            g.Clear(Color.FromArgb(214, 220, 228));
            IEnumerable<HeadlessWindow> popups = headless.Windows.Where(w => w.Visible && w.Surface is not null && w.Options.Kind == PlatformWindowKind.Popup);
            foreach (HeadlessWindow window in popups.Prepend(main))
            {
                Bitmap surface = window.Surface!;
                Point at = new((int)Math.Round((window.Bounds.X - area.X) * scale), (int)Math.Round((window.Bounds.Y - area.Y) * scale));
                g.DrawImage(surface, new Rectangle(at, surface.Size), new Rectangle(Point.Empty, surface.Size), GraphicsUnit.Pixel);
            }
        }

        result.Save(Path.GetFullPath(path), ImageFormat.Png);
        Console.WriteLine($"{path} ({result.Width}x{result.Height})");
        return true;
    }
}
