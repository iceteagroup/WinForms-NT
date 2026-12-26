// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Text;

namespace System.Windows.Forms.Tests;

public class ThemeTests : HeadlessTest
{
    /// <summary>The same form in every theme: a text box, a spin box, scroll bars, panels and the renderers.</summary>
    private static Form CreateForm()
    {
        Form form = new()
        {
            Text = "Themes",
            ClientSize = new Size(580, 560),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
        };

        form.Controls.Add(new TextBox { Text = "Text box", Bounds = new Rectangle(10, 10, 150, 23) });
        form.Controls.Add(new TextBox { Text = "Read-only", ReadOnly = true, Bounds = new Rectangle(170, 10, 150, 23) });
        form.Controls.Add(new NumericUpDown { Value = 42, Bounds = new Rectangle(330, 10, 80, 23) });
        form.Controls.Add(new VScrollBar { Bounds = new Rectangle(420, 10, 17, 70), Maximum = 100, LargeChange = 20 });
        form.Controls.Add(new HScrollBar { Bounds = new Rectangle(445, 10, 120, 17), Maximum = 100, LargeChange = 20, Value = 30 });
        form.Controls.Add(new Panel { Bounds = new Rectangle(445, 35, 120, 45), BorderStyle = BorderStyle.Fixed3D, BackColor = SystemColors.Window });
        form.Controls.Add(new TextBox { Multiline = true, ScrollBars = ScrollBars.Vertical, Text = "Multiline\r\ntext box\r\nwith a\r\nscroll bar", Bounds = new Rectangle(10, 40, 400, 40) });

        Panel renderers = new() { Bounds = new Rectangle(10, 90, 560, 460) };
        renderers.Paint += (s, e) => VisualStylesTests.DrawRenderers(e.Graphics);
        form.Controls.Add(renderers);
        return form;
    }

    [Fact]
    public void BuiltInThemes_AreListedAndSelectable()
    {
        Assert.Equal(["windows11-light", "windows11-dark", "classic", "react-light", "react-dark", "bootstrap-light", "bootstrap-dark", "macos-light", "macos-dark", "gnome-light", "gnome-dark", "android-light", "android-dark", "ios-light", "ios-dark", "neumorphic-light", "neumorphic-dark"], Application.BuiltInThemes);
        Assert.Equal("windows11-light", Application.ThemeName);

        int changes = 0;
        EventHandler handler = (s, e) => changes++;
        Application.ThemeChanged += handler;
        try
        {
            foreach (string name in Application.BuiltInThemes)
            {
                Application.SetTheme(name);
                Assert.Equal(name, Application.ThemeName);
            }

            Application.SetTheme("dark");
            Assert.Equal("windows11-dark", Application.ThemeName);
            Assert.True(NTTheme.IsDark);

            Application.ResetTheme();
            Assert.Equal("windows11-light", Application.ThemeName);
            Assert.False(NTTheme.IsDark);
            Assert.Equal(Application.BuiltInThemes.Count + 2, changes);
        }
        finally
        {
            Application.ThemeChanged -= handler;
        }

        Assert.Throws<FileNotFoundException>(() => Application.SetTheme("no-such-theme"));
    }

    [Fact]
    public void SetTheme_ReadsFilesAndStreams()
    {
        const string Json = """{ "name": "red", "base": "classic", "palette": { "Control": "#FF0000" } }""";
        string path = Path.Combine(Path.GetTempPath(), $"wfnt-theme-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, Json);
        try
        {
            Application.SetTheme(path);
            Assert.Equal("red", Application.ThemeName);
            Assert.Equal(Color.FromArgb(255, 0, 0), NTTheme.Get(KnownColor.Control));
            Assert.Equal(Color.FromArgb(0x0A, 0x24, 0x6A), NTTheme.Get(KnownColor.Highlight));

            Application.SetTheme(new MemoryStream(Encoding.UTF8.GetBytes(Json.Replace("#FF0000", "#00FF00"))));
            Assert.Equal(Color.FromArgb(0, 255, 0), NTTheme.Get(KnownColor.Control));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SameForm_RendersInEveryTheme_WithTheSameLayout()
    {
        using Form form = CreateForm();
        form.Show();
        Size clientSize = form.ClientSize;

        List<Bitmap> shots = [];
        Rectangle caption = Rectangle.Empty;
        Rectangle macClose = Rectangle.Empty;
        Rectangle gnomeClose = Rectangle.Empty;
        foreach (string name in Application.BuiltInThemes)
        {
            Application.SetTheme(name);
            DoEvents();
            Assert.Equal(clientSize, form.ClientSize);

            // The client size is kept when the non-client metrics of the theme differ (the size follows them).
            Assert.Equal(clientSize + NTFormChrome.GetPadding(form).Size, form.Size);
            shots.Add(new Bitmap(Snapshot(form, $"Theme_{name}")));
            if (name == "classic")
            {
                caption = NTFormChrome.GetCaptionRectangle(form);
            }
            else if (name == "macos-light")
            {
                // Traffic lights on the left, close first.
                (NTFormChrome.Part part, Rectangle bounds) = NTFormChrome.GetButtons(form)[0];
                Assert.Equal(NTFormChrome.Part.Close, part);
                Assert.True(bounds.X < 40);
                macClose = bounds;
            }
            else if (name == "gnome-light")
            {
                // Round buttons on the right, close last.
                (NTFormChrome.Part part, Rectangle bounds) = NTFormChrome.GetButtons(form)[0];
                Assert.Equal(NTFormChrome.Part.Close, part);
                Assert.True(bounds.Right > form.Width - 20);
                gnomeClose = bounds;
            }
        }

        Application.ResetTheme();

        // The themes look different: control face, caption.
        Color Face(Bitmap b) => b.GetPixel(form.Width / 2, form.Height - 10);
        Assert.Equal(Color.FromArgb(0xF0, 0xF0, 0xF0).ToArgb(), Face(shots[0]).ToArgb());
        Assert.Equal(Color.FromArgb(0x20, 0x20, 0x20).ToArgb(), Face(shots[1]).ToArgb());
        Assert.Equal(Color.FromArgb(0xD4, 0xD0, 0xC8).ToArgb(), Face(shots[2]).ToArgb());
        Assert.Equal(Color.FromArgb(0xFA, 0xFA, 0xFA).ToArgb(), Face(shots[3]).ToArgb());
        Assert.Equal(Color.FromArgb(0x09, 0x09, 0x0B).ToArgb(), Face(shots[4]).ToArgb());
        Assert.Equal(Color.FromArgb(0xF8, 0xF9, 0xFA).ToArgb(), Face(shots[5]).ToArgb());
        Assert.Equal(Color.FromArgb(0x21, 0x25, 0x29).ToArgb(), Face(shots[6]).ToArgb());
        Assert.Equal(Color.FromArgb(0xEC, 0xEC, 0xEC).ToArgb(), Face(shots[7]).ToArgb());
        Assert.Equal(Color.FromArgb(0x2A, 0x2A, 0x2A).ToArgb(), Face(shots[8]).ToArgb());

        // macOS: a red close light (the form is active), rounded window corners (transparent corner pixel).
        Color light = shots[7].GetPixel(macClose.X + macClose.Width / 2, macClose.Y + macClose.Height / 2);
        Assert.True(light.R > 0xE0 && light.G < 0x80 && light.B < 0x80, $"Close light: {light}");
        Rectangle frame = NTFormChrome.GetFrame(form);
        Assert.Equal(0, shots[7].GetPixel(frame.X + 1, frame.Y + 1).A);
        Assert.Equal(255, shots[3].GetPixel(frame.X + 1, frame.Y + 1).A);
        Assert.Equal(Color.FromArgb(0xFA, 0xFA, 0xFA).ToArgb(), Face(shots[9]).ToArgb());
        Assert.Equal(Color.FromArgb(0x24, 0x24, 0x24).ToArgb(), Face(shots[10]).ToArgb());
        Color gnomeButton = shots[9].GetPixel(gnomeClose.X + gnomeClose.Width / 2 - 8, gnomeClose.Y + gnomeClose.Height / 2);
        Assert.Equal(Color.FromArgb(0xDF, 0xDF, 0xE1).ToArgb(), gnomeButton.ToArgb());
        Assert.Equal(0, shots[9].GetPixel(frame.X + 1, frame.Y + 1).A);
        Assert.True(NTTheme.GetBuiltInTheme("react-dark")!.IsDark && NTTheme.GetBuiltInTheme("bootstrap-dark")!.IsDark);

        // Android (Material 3 surfaces) and iOS (grouped backgrounds), with rounded window corners.
        Assert.Equal(Color.FromArgb(0xFE, 0xF7, 0xFF).ToArgb(), Face(shots[11]).ToArgb());
        Assert.Equal(Color.FromArgb(0x14, 0x12, 0x18).ToArgb(), Face(shots[12]).ToArgb());
        Assert.Equal(Color.FromArgb(0xF2, 0xF2, 0xF7).ToArgb(), Face(shots[13]).ToArgb());
        Assert.Equal(Color.FromArgb(0x00, 0x00, 0x00).ToArgb(), Face(shots[14]).ToArgb());
        Assert.True(NTTheme.GetBuiltInTheme("android-dark")!.IsDark && NTTheme.GetBuiltInTheme("ios-dark")!.IsDark);
        Assert.Equal(0, shots[11].GetPixel(frame.X + 1, frame.Y + 1).A);
        Assert.Equal(0, shots[14].GetPixel(frame.X + 1, frame.Y + 1).A);

        // Classic: the caption gradient starts dark blue, and the frame is painted (no transparent margin).
        Color captionStart = shots[2].GetPixel(caption.X + 30, caption.Y + 2);
        Assert.True(captionStart.B > 0x60 && captionStart.R < 0x40, $"Classic caption: {captionStart}");
        Assert.Equal(255, shots[2].GetPixel(2, form.Height / 2).A);
        Assert.Equal(0, shots[0].GetPixel(2, form.Height / 2).A);

        // A side-by-side image of the three themes, for the documentation.
        // Side-by-side images for the documentation: the original three, and the modern four.
        SaveRow(shots.Take(3).ToList(), "Theme_all");
        SaveRow(shots.Skip(3).Take(4).ToList(), "Theme_modern");
        SaveRow(shots.Skip(7).Take(2).ToList(), "Theme_macos");
        SaveRow(shots.Skip(9).Take(2).ToList(), "Theme_gnome");
        SaveRow(shots.Skip(11).Take(2).ToList(), "Theme_android");
        SaveRow(shots.Skip(13).Take(2).ToList(), "Theme_ios");
        SaveRow(shots.Skip(15).Take(2).ToList(), "Theme_neumorphic");
        shots.ForEach(s => s.Dispose());
    }

    private static void SaveRow(List<Bitmap> shots, string name)
    {
        using Bitmap all = new(shots.Sum(s => s.Width) + 20 * (shots.Count - 1), shots.Max(s => s.Height), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(all))
        {
            g.Clear(Color.FromArgb(0x60, 0x70, 0x80));
            int x = 0;
            foreach (Bitmap shot in shots)
            {
                g.DrawImage(shot, x, 0);
                x += shot.Width + 20;
            }
        }

        all.Save(Path.Combine(AppContext.BaseDirectory, "screenshots", name + ".png"), ImageFormat.Png);
    }

    [Theory]
    [InlineData("macos-light")]
    [InlineData("react-light")]
    [InlineData("gnome-dark")]
    [InlineData("android-light")]
    [InlineData("ios-dark")]
    [InlineData("neumorphic-light")]
    public void TinyControls_PaintInRoundedThemes(string theme)
    {
        Application.SetTheme(theme);
        using Form form = new() { ClientSize = new Size(100, 60), StartPosition = FormStartPosition.Manual };
        form.Controls.Add(new Button { Bounds = new Rectangle(5, 5, 1, 1) });
        form.Controls.Add(new Button { Bounds = new Rectangle(10, 5, 2, 2) });
        form.Controls.Add(new TextBox { Bounds = new Rectangle(20, 5, 3, 3) });
        form.Controls.Add(new CheckBox { Bounds = new Rectangle(30, 5, 1, 1) });
        form.Show();
        Snapshot(form, "Theme_TinyControls_" + theme);
    }
}
