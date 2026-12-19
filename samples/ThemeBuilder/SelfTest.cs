// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform;
using System.Windows.Forms.Platform.Headless;

namespace ThemeBuilder;

/// <summary>
///  <c>ThemeBuilder --selftest</c> with <c>WINFORMS_NT_PLATFORM=headless</c>: checks the builder end to end. Every
///  built-in theme read as a document is accepted by the theme engine (as overrides of its base and standalone); the
///  model resolves references and finds their users; the real window is driven with the mouse and the keyboard (a
///  color typed in the palette grid, a rejected metric, an accent preset, undo and redo, live preview, compare with
///  the base); parts, images and a theme file round trip. Prints one line per check; exits with the number of failures.
/// </summary>
internal static class SelfTest
{
    private static int s_failures;

    internal static int Run()
    {
        if (Application.Platform is not HeadlessPlatform headless)
        {
            Console.Error.WriteLine("--selftest needs WINFORMS_NT_PLATFORM=headless.");
            return 2;
        }

        headless.Screens = [headless.Screens[0] with { Bounds = new Rectangle(0, 0, 1920, 1200), WorkingArea = new Rectangle(0, 0, 1920, 1160) }];
        AnimationSettings.ThemeAnimationsEnabled = false;
        string folder = Path.Combine(Path.GetTempPath(), $"themebuilder-selftest-{Environment.ProcessId}");
        Directory.CreateDirectory(folder);
        try
        {
            BuiltInThemes();
            Model();
            Window(headless, folder);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }

        Console.WriteLine(s_failures == 0 ? "All checks passed." : $"{s_failures} check(s) failed.");
        return s_failures;
    }

    private static void Check(bool ok, string what)
    {
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}");
        if (!ok)
        {
            s_failures++;
        }
    }

    private static void BuiltInThemes()
    {
        foreach (string name in Application.BuiltInThemes)
        {
            using Stream stream = typeof(Form).Assembly.GetManifestResourceStream($"System.Windows.Forms.Themes.{name}.json")!;
            ThemeDocument document = new();
            document.Load(new StreamReader(stream).ReadToEnd());
            Check(Applies(document.ToJson()) && Application.ThemeName == name, $"{name}: read as {document.OverrideCount} overrides of {document.BaseName}, applied");
            Check(Applies(document.ToJson(standalone: true)), $"{name}: standalone export applied");
        }

        Application.ResetTheme();
    }

    private static bool Applies(string json)
    {
        try
        {
            Application.SetTheme(new MemoryStream(Encoding.UTF8.GetBytes(json)));
            return true;
        }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or InvalidOperationException or System.Text.Json.JsonException)
        {
            Console.WriteLine("     " + ex.Message);
            return false;
        }
    }

    private static void Model()
    {
        ThemeDocument document = new();
        document.Set(ThemeSection.Palette, "Accent", "#FF0000");
        Check(document.PaletteColor("Accent") == Color.FromArgb(255, 0, 0), "an override resolves");
        Check(document.PaletteColor("Button.HotBorder") == Color.FromArgb(255, 0, 0), "references of the base theme follow the override");
        Check(document.ResolveColor("@Accent/50%")?.A == 127, "opacity of a reference");
        Check(document.ResolveColor("system:Caption, #102030") == Color.FromArgb(0x10, 0x20, 0x30), "system colors resolve to their fallback");
        Check(document.UsedBy(ThemeSection.Palette, "Accent").Contains("Button.HotBorder"), "Accent is used by Button.HotBorder");
        document.Set(ThemeSection.Palette, "Accent", "#0078d7");
        Check(!document.IsOverridden(ThemeSection.Palette, "Accent"), "the base value removes the override");
        document.Set(ThemeSection.Parts, "BUTTON/1/1", """{ "fill":  "@Accent" }""");
        document.Set(ThemeSection.Parts, "BUTTON/1/1", """{"fill":"@Accent"}""");
        Check(document.Overrides(ThemeSection.Parts).Count == 1, "parts compare without their formatting");
        Check(Math.Abs(ContrastPanel.Ratio(Color.Black, Color.White) - 21) < 0.01, "contrast of black on white is 21:1");
        ThemeDocument again = new();
        again.Load(document.ToJson());
        Check(again.ToJson() == document.ToJson(), "the theme file round trips");
    }

    private static void Window(HeadlessPlatform headless, string folder)
    {
        using MainForm form = new() { StartPosition = FormStartPosition.Manual, Location = new Point(20, 20), Size = new Size(1400, 900) };
        form.Show();
        Pump(400);
        HeadlessWindow window = headless.Windows.First(w => w.Visible && w.Options.Kind is not (PlatformWindowKind.Popup or PlatformWindowKind.Tooltip));
        ThemeDocument document = form.Document;
        string Preview() => Application.GetThemeName(form.Preview) ?? "(none)";
        Check(Preview() == "my-theme", $"the new theme is applied to the preview ({Preview()})");
        Check(Application.ThemeName == "windows11-light", $"the builder keeps the application theme ({Application.ThemeName})");

        // A color typed in the palette grid.
        form.EditorTabs.SelectedIndex = 1;
        Pump(200);
        EntryGrid colors = form.GridFor(ThemeSection.Palette);
        colors.Reveal("Accent");
        Pump(200);
        DataGridView grid = colors.Grid;
        DataGridViewRow row = grid.Rows.Cast<DataGridViewRow>().First(r => (string?)r.Tag == "Accent");
        Click(window, grid, grid.GetCellDisplayRectangle(2, row.Index, false));
        Pump(100);
        window.KeyPress(Keys.F2);
        Pump(100);
        window.KeyPress(Keys.Control | Keys.A);
        window.Type("#C2185B");
        window.KeyPress(Keys.Enter);
        Pump(500);
        Check(document.Get(ThemeSection.Palette, "Accent") == "#C2185B", $"a color typed in the grid ({document.Get(ThemeSection.Palette, "Accent")})");
        Check(form.Dirty && form.Text.Contains('*'), "the title shows the change");
        Check(form.StatusText.StartsWith("Applied", StringComparison.Ordinal), $"live preview applied it ({form.StatusText})");

        // A metric that is not a number is refused.
        form.EditorTabs.SelectedIndex = 2;
        Pump(200);
        EntryGrid metrics = form.GridFor(ThemeSection.Metrics);
        metrics.Reveal("Window.CornerRadius");
        Pump(200);
        DataGridView metricGrid = metrics.Grid;
        DataGridViewRow metricRow = metricGrid.Rows.Cast<DataGridViewRow>().First(r => (string?)r.Tag == "Window.CornerRadius");
        Click(window, metricGrid, metricGrid.GetCellDisplayRectangle(2, metricRow.Index, false));
        window.KeyPress(Keys.F2);
        window.KeyPress(Keys.Control | Keys.A);
        window.Type("round");
        window.KeyPress(Keys.Enter);
        Pump(200);
        Check(!document.IsOverridden(ThemeSection.Metrics, "Window.CornerRadius") && metricRow.ErrorText.Length > 0, "a metric that is not a number is refused");
        window.KeyPress(Keys.Control | Keys.A);
        window.Type("14");
        window.KeyPress(Keys.Enter);
        Pump(300);
        Check(document.Get(ThemeSection.Metrics, "Window.CornerRadius") == "14", "a metric typed in the grid");

        // Undo and redo with the keyboard.
        window.KeyPress(Keys.Control | Keys.Z);
        Pump(300);
        Check(!document.IsOverridden(ThemeSection.Metrics, "Window.CornerRadius"), "Ctrl+Z undoes the metric");
        window.KeyPress(Keys.Control | Keys.Y);
        Pump(300);
        Check(document.Get(ThemeSection.Metrics, "Window.CornerRadius") == "14", "Ctrl+Y redoes it");

        // An accent preset of the quick page.
        form.EditorTabs.SelectedIndex = 0;
        Pump(300);
        SwatchButton preset = form.Quick.AccentPresets[2];
        Click(window, preset, preset.ClientRectangle);
        Pump(500);
        Check(document.Get(ThemeSection.Palette, "Accent") == ThemeDocument.ToHex(preset.Color) && document.IsOverridden(ThemeSection.Palette, "AccentLight"),
            $"an accent preset sets the accent and its shades ({document.Get(ThemeSection.Palette, "Accent")}, {document.Get(ThemeSection.Palette, "AccentLight")})");
        Check(form.Quick.Contrast.Failing == 0, "the default palette passes the contrast checks");

        // Compare with the base, live preview off and on.
        window.KeyPress(Keys.F7);
        Pump(300);
        Check(Preview() == "windows11-light", $"F7 shows the base theme in the preview ({Preview()})");
        window.KeyPress(Keys.F7);
        Pump(300);
        Check(Preview() == "my-theme", "F7 again shows the theme");
        window.KeyPress(Keys.F6);
        Pump(300);
        document.Name = "not-applied";
        Pump(500);
        Check(Preview() == "my-theme", "without live preview a change is not applied");
        window.KeyPress(Keys.F5);
        Pump(300);
        Check(Preview() == "not-applied", "F5 applies it");
        window.KeyPress(Keys.F6);
        document.Name = "my-theme";
        Pump(500);
        Check(Preview() == "my-theme", "live preview on applies the changes again");

        // Only the preview (and the windows shown for it) is drawn with the theme: the builder keeps its colors.
        form.EditorTabs.SelectedIndex = 0;
        form.Preview.Tabs.SelectedIndex = 4;
        document.SetMany(ThemeSection.Palette, [new("Control", "#203040"), new("Window", "#203040"), new("Tab.Pane", "#203040"), new("Window.Caption.Back", "#FF00FF"), new("Window.Caption.BackInactive", "#FF00FF")]);
        Pump(600);
        TabPage page = form.Preview.Tabs.SelectedTab!;
        Color previewPixel = Pixel(window, page, new Point(page.ClientSize.Width - 8, page.ClientSize.Height - 8));
        Control builderArea = form.Preview.Parent!;
        Color builderPixel = Pixel(window, builderArea, new Point(builderArea.ClientSize.Width - 2, builderArea.ClientSize.Height / 2));
        Check(previewPixel.ToArgb() == Color.FromArgb(0x20, 0x30, 0x40).ToArgb(), $"the preview is drawn with the theme ({previewPixel})");
        Check(builderPixel.ToArgb() != Color.FromArgb(0x20, 0x30, 0x40).ToArgb() && builderPixel.R > 200, $"the builder is not ({builderPixel})");
        Color builderCaption = Pixel(window, form, new Point(form.Width / 2, 6), nonClient: true);
        Check(builderCaption.ToArgb() != Color.Magenta.ToArgb(), $"the builder's title bar is not ({builderCaption})");
        using (Form shown = new() { Text = "Shown for the preview", Size = new Size(300, 200), StartPosition = FormStartPosition.Manual, Location = new Point(200, 200) })
        {
            shown.Show(form.Preview);
            Pump(400);
            HeadlessWindow? other = headless.Windows.FirstOrDefault(w => w != window && w.Visible && w.Surface is not null && w.Options.Kind is not (PlatformWindowKind.Popup or PlatformWindowKind.Tooltip));
            Color caption = other is null ? Color.Empty : Pixel(other, shown, new Point(shown.Width / 2, 6), nonClient: true);
            Check(caption.ToArgb() == Color.Magenta.ToArgb(), $"a window shown for the preview is drawn with the theme ({caption})");
            shown.Close();
        }

        document.SetMany(ThemeSection.Palette, [new("Control", null), new("Window", null), new("Tab.Pane", null), new("Window.Caption.Back", null), new("Window.Caption.BackInactive", null)]);
        Pump(400);

        // A part the engine rejects is reported and the previous theme stays.
        document.Set(ThemeSection.Parts, "BUTTON/1/2", """{ "fill": 12 }""");
        Pump(500);
        Check(form.StatusText.Contains("could not be applied", StringComparison.Ordinal) && Preview() == "my-theme", "a rejected theme is reported");
        document.Set(ThemeSection.Parts, "BUTTON/1/2", null);

        // An image used by a part.
        using (Bitmap bitmap = new(12, 12, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.SteelBlue);
            }

            using MemoryStream png = new();
            bitmap.Save(png, ImageFormat.Png);
            document.Set(ThemeSection.Images, "button-face", Convert.ToBase64String(png.ToArray()));
        }

        document.Set(ThemeSection.Parts, "BUTTON/1/1", """{ "image": "button-face", "imageMargins": [4, 4, 4, 4] }""");
        Pump(500);
        Check(form.Images.Count >= 1 && ImagesEditor.Decode(document.Get(ThemeSection.Images, "button-face"))?.Width == 12, "an image is listed and decodes");
        Check(document.UsedBy(ThemeSection.Images, "button-face").Contains("BUTTON/1/1"), "the part using it is found");
        Check(form.StatusText.StartsWith("Applied", StringComparison.Ordinal), $"the theme with an image applies ({form.StatusText})");

        // The name typed on the quick page; a theme opened while the box has the focus is not overwritten by it.
        form.EditorTabs.SelectedIndex = 0;
        Pump(200);
        form.Quick.AutoScrollPosition = Point.Empty;
        Pump(100);
        Click(window, form.Quick.NameBox, form.Quick.NameBox.ClientRectangle);
        window.KeyPress(Keys.Control | Keys.A);
        window.Type("typed-name");
        window.KeyPress(Keys.Enter);
        Pump(300);
        Check(document.Name == "typed-name", $"a name typed on the quick page ({document.Name})");
        string current = document.ToJson();
        document.Load(current.Replace("\"typed-name\"", "\"loaded-name\"", StringComparison.Ordinal));
        Pump(300);
        Click(window, form.Quick.AuthorBox, form.Quick.AuthorBox.ClientRectangle);
        Pump(300);
        Check(document.Name == "loaded-name" && form.Quick.NameBox.Text == "loaded-name", $"a theme opened while the name has the focus keeps its name ({document.Name})");

        // Save, open, the JSON page.
        document.Name = "selftest";
        string path = Path.Combine(folder, "selftest.json");
        Check(form.SaveTo(path) && !form.Dirty, "saved");
        string saved = document.ToJson();
        document.Reset();
        form.LoadFile(path);
        Pump(300);
        Check(document.ToJson() == saved && !form.Dirty && Preview() == "selftest", "opened again, unchanged and applied");
        Application.SetTheme(path);
        Check(Application.ThemeName == "selftest", "Application.SetTheme(path) accepts the saved file");
        Application.ResetTheme();

        form.Close();
        Pump(100);
    }

    /// <summary>
    ///  The pixel of the window surface at <paramref name="point"/>: client coordinates of <paramref name="control"/>,
    ///  or with <paramref name="nonClient"/> coordinates of its window (the caption of a form).
    /// </summary>
    private static Color Pixel(HeadlessWindow window, Control control, Point point, bool nonClient = false)
    {
        Point screen = nonClient ? new Point(control.Left + point.X, control.Top + point.Y) : control.PointToScreen(point);
        if (nonClient && control.Parent is { } parent)
        {
            screen = parent.PointToScreen(new Point(control.Left + point.X, control.Top + point.Y));
        }

        int x = (int)((screen.X - window.Bounds.X) * window.Scale);
        int y = (int)((screen.Y - window.Bounds.Y) * window.Scale);
        Bitmap? surface = window.Surface;
        return surface is not null && x >= 0 && y >= 0 && x < surface.Width && y < surface.Height ? surface.GetPixel(x, y) : Color.Empty;
    }

    /// <summary>A click in the middle of <paramref name="bounds"/> (client coordinates of <paramref name="control"/>).</summary>
    private static void Click(HeadlessWindow window, Control control, Rectangle bounds)
    {
        Point screen = control.PointToScreen(new Point(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)));
        window.MouseMove(screen.X - window.Bounds.X, screen.Y - window.Bounds.Y);
        window.Click(screen.X - window.Bounds.X, screen.Y - window.Bounds.Y);
        Pump(100);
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
}
