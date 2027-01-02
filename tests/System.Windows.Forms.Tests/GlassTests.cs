// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;
using System.Windows.Forms.Animation;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Glass (docs/GLASS.md): what it shows, when it is light, dark or solid, and that what is painted in parts is what a
///  whole paint shows.
/// </summary>
public class GlassTests : HeadlessTest
{
    /// <summary>A picture to look at through the glass: text lines on a gradient.</summary>
    private sealed class Picture : Control
    {
        public Picture() => SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

        public Color From { get; set; } = Color.SkyBlue;

        public Color To { get; set; } = Color.MistyRose;

        public bool Stripes { get; set; }

        protected override void OnPaint(PaintEventArgs e)
        {
            using LinearGradientBrush back = new(ClientRectangle, From, To, 60f);
            e.Graphics.FillRectangle(back, ClientRectangle);
            if (Stripes)
            {
                using SolidBrush stripe = new(ForeColor);
                for (int x = 0; x < Width; x += 8)
                {
                    e.Graphics.FillRectangle(stripe, x, 0, 4, Height);
                }

                return;
            }

            using Font font = new("DejaVu Sans", 14, FontStyle.Bold);
            for (int y = 4; y < Height; y += 34)
            {
                TextRenderer.DrawText(e.Graphics, "Liquid glass over text", font, new Point(6, y), ForeColor);
            }
        }
    }

    private static Form CreateForm(Size size, params Control[] controls)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = size,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };
        form.Controls.AddRange(controls);
        return form;
    }

    private static T Of<T>(T control, GlassMaterial material = GlassMaterial.Bar) where T : Control
    {
        Glass.SetMaterial(control, material);
        return control;
    }

    private static ToolStrip Strip(params string[] texts)
    {
        ToolStrip strip = Of(new ToolStrip { Dock = DockStyle.None, GripStyle = ToolStripGripStyle.Hidden, AutoSize = false, Size = new Size(190, 46), Padding = new Padding(8, 4, 8, 4) });
        foreach (string text in texts)
        {
            strip.Items.Add(new ToolStripButton(text) { AutoSize = false, Size = new Size(56, 36) });
        }

        return strip;
    }

    private static int Spread(Bitmap surface, int left, int right, int y)
    {
        int[] reds = [.. Enumerable.Range(left, right - left).Select(x => (int)surface.GetPixel(x, y).R)];
        return reds.Max() - reds.Min();
    }

    /// <summary>The pixels shown are the ones a paint of the whole window shows.</summary>
    private static void AssertSameAsWhole(Form form, string step)
    {
        DoEvents();
        using Bitmap shown = new(WindowOf(form).Surface!);
        form.Invalidate(true);
        DoEvents();
        Bitmap whole = WindowOf(form).Surface!;
        for (int y = 0; y < whole.Height; y++)
        {
            for (int x = 0; x < whole.Width; x++)
            {
                Color a = shown.GetPixel(x, y), b = whole.GetPixel(x, y);
                if (Math.Abs(a.R - b.R) > 1 || Math.Abs(a.G - b.G) > 1 || Math.Abs(a.B - b.B) > 1)
                {
                    Assert.Fail($"{step}: {a} at {x}, {y} instead of {b}");
                }
            }
        }
    }

    [Fact]
    public void Glass_BlursWhatIsBehindIt_AndHasAShadow()
    {
        Application.SetTheme("ios-light");
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.White, To = Color.White, ForeColor = Color.SteelBlue, Stripes = true };
        Panel bar = Of(new Panel { Bounds = new Rectangle(60, 60, 200, 46) });
        using Form form = CreateForm(new Size(320, 180), bar, picture);
        form.Show();
        Bitmap s = Snapshot(form, "Glass_Blur");

        Assert.True(Glass.IsActive(bar));
        Assert.True(Spread(s, 10, 50, 83) > 100, "the stripes");
        Assert.True(Spread(s, 130, 190, 83) < 30, $"blurred: {Spread(s, 130, 190, 83)}");

        // The corner is round, and the page far from the glass is not touched.
        using Bitmap without = new(s);
        Glass.SetMaterial(bar, GlassMaterial.None);
        bar.Visible = false;
        DoEvents();
        s = WindowOf(form).Surface!;
        Assert.Equal(s.GetPixel(5, 5), without.GetPixel(5, 5));
        Assert.Equal(s.GetPixel(300, 170), without.GetPixel(300, 170));
        Assert.True(Math.Abs(s.GetPixel(62, 62).R - without.GetPixel(62, 62).R) < 40);
        Assert.True(s.GetPixel(164, 112).R > without.GetPixel(164, 112).R, "the shadow under it");
    }

    [Fact]
    public void Bar_TurnsDarkOverSomethingDark_AndTellsTheControlsOnIt()
    {
        Application.SetTheme("ios-light");
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.White, To = Color.White, ForeColor = Color.LightGray };
        Label label = new() { Text = "On glass", AutoSize = true, Location = new Point(20, 14) };
        Label own = new() { Text = "Own", ForeColor = Color.Red, AutoSize = true, Location = new Point(110, 14) };
        Panel bar = Of(new Panel { Bounds = new Rectangle(40, 60, 200, 46), Controls = { label, own } });
        Panel sheet = Of(new Panel { Bounds = new Rectangle(40, 120, 200, 46) }, GlassMaterial.Sheet);
        using Form form = CreateForm(new Size(300, 180), bar, sheet, picture);
        form.Show();
        DoEvents();
        Assert.False(Glass.IsDark(bar));
        Assert.Equal(Color.Black, label.ForeColor);
        Assert.Equal(Color.Transparent, label.BackColor);
        Assert.Equal(SystemColors.Control, bar.BackColor);

        int changed = 0;
        label.ForeColorChanged += (_, _) => changed++;
        own.ForeColorChanged += (_, _) => Assert.Fail("has its own color");
        picture.From = picture.To = Color.Black;
        picture.ForeColor = Color.DimGray;
        picture.Invalidate();
        DoEvents();
        Assert.True(Glass.IsDark(bar));
        Assert.Equal(Color.White, label.ForeColor);
        Assert.Equal(Color.Red, own.ForeColor);
        Assert.Equal(1, changed);

        // A sheet follows the theme, and an appearance is fixed.
        Assert.False(Glass.IsDark(sheet));
        Glass.SetAppearance(bar, GlassAppearance.Light);
        Assert.Equal(Color.Black, label.ForeColor);
        Glass.SetAppearance(sheet, GlassAppearance.Dark);
        Assert.True(Glass.IsDark(sheet));
        Application.SetTheme("ios-dark");
        Glass.SetAppearance(sheet, GlassAppearance.Automatic);
        Assert.True(Glass.IsDark(sheet));
    }

    [Fact]
    public void Chart_OnGlass_ShowsTheGlass()
    {
        Application.SetTheme("ios-light");
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.Teal, To = Color.Teal };
        ChartView chart = new() { Bounds = new Rectangle(20, 20, 220, 140), Animated = false };
        ChartSeries series = new() { Name = "A" };
        series.Points.Add(new ChartPoint { Category = "1", Value = 1 });
        series.Points.Add(new ChartPoint { Category = "2", Value = 2 });
        chart.Series.Add(series);
        Panel sheet = Of(new Panel { Bounds = new Rectangle(20, 20, 260, 180), Controls = { chart } }, GlassMaterial.Sheet);
        using Form form = CreateForm(new Size(300, 220), sheet, picture);
        form.Show();
        DoEvents();
        Point corner = new(20 + 20 + 3, 20 + 20 + 136);
        Color with = WindowOf(form).Surface!.GetPixel(corner.X, corner.Y);
        chart.Visible = false;
        DoEvents();
        Assert.Equal(WindowOf(form).Surface!.GetPixel(corner.X, corner.Y), with);

        // With a background of its own, and where the glass is solid, it paints the background of the theme.
        chart.Visible = true;
        chart.BackColor = Color.White;
        DoEvents();
        Assert.Equal(Color.White.ToArgb(), WindowOf(form).Surface!.GetPixel(corner.X, corner.Y).ToArgb());
        chart.ResetBackColor();
        Glass.SetMaterial(sheet, GlassMaterial.None);
        DoEvents();
        Assert.Equal(Color.White.ToArgb(), WindowOf(form).Surface!.GetPixel(corner.X, corner.Y).ToArgb());
    }

    [Fact]
    public void DefaultButton_OnGlass_HasTheTextColorOfTheTheme()
    {
        Application.SetTheme("ios-light");
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.White, To = Color.White };
        Button button = new() { Text = "MMMM", Font = new Font("DejaVu Sans", 14, FontStyle.Bold), Bounds = new Rectangle(20, 20, 160, 44) };
        Panel sheet = Of(new Panel { Bounds = new Rectangle(20, 20, 200, 90), Controls = { button } }, GlassMaterial.Sheet);
        using Form form = CreateForm(new Size(240, 130), sheet, picture);
        form.AcceptButton = button;
        form.Show();
        DoEvents();
        (bool Light, bool Dark) Text()
        {
            Bitmap s = WindowOf(form).Surface!;
            float[] text = [.. Enumerable.Range(70, 100).Select(x => s.GetPixel(x, 62).GetBrightness())];
            return (text.Max() > 0.95f, text.Min() < 0.1f);
        }

        Assert.Equal((true, false), Text());

        // A color of its own stays.
        button.ForeColor = Color.FromArgb(40, 0, 0);
        DoEvents();
        Assert.Equal((false, true), Text());
    }

    [Fact]
    public void Fade_EndsWithTheOtherLook()
    {
        Application.SetTheme("ios-light");
        AnimationSettings.ReduceMotion = false;
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.White, To = Color.White, ForeColor = Color.White };
        Panel bar = Of(new Panel { Bounds = new Rectangle(40, 60, 200, 46) });
        using Form form = CreateForm(new Size(300, 180), bar, picture);
        form.Show();
        DoEvents();
        picture.From = picture.To = picture.ForeColor = Color.Black;
        picture.Invalidate();
        DoEvents();
        int first = WindowOf(form).Surface!.GetPixel(140, 83).R;
        long end = Environment.TickCount64 + 400;
        while (Environment.TickCount64 < end)
        {
            DoEvents();
            Thread.Sleep(10);
        }

        int last = WindowOf(form).Surface!.GetPixel(140, 83).R;
        Assert.True(first > last + 20, $"{first} fades to {last}");
        AssertSameAsWhole(form, "after the fade");
    }

    [Fact]
    public void Glass_IsSolid_WhereItShouldBe()
    {
        Application.SetTheme("windows11-light");
        Picture picture = new() { Dock = DockStyle.Fill, Stripes = true };
        Label label = new() { Text = "Label", AutoSize = true, Location = new Point(20, 14) };
        Panel bar = Of(new Panel { Bounds = new Rectangle(40, 60, 200, 46), Controls = { label } });
        using Form form = CreateForm(new Size(300, 180), bar, picture);
        form.Show();
        void AssertSolid(Color color, string why)
        {
            DoEvents();
            Assert.False(Glass.IsActive(bar), why);
            Assert.Equal(color.ToArgb(), WindowOf(form).Surface!.GetPixel(200, 83).ToArgb());
            Assert.Equal(SystemColors.WindowText, label.ForeColor);
        }

        AssertSolid(NTTheme.Get(KnownColor.Window), "no glass in the theme");
        bar.BackColor = Color.Beige;
        AssertSolid(Color.Beige, "its own color");
        bar.ResetBackColor();
        Application.SetTheme("ios-light");
        DoEvents();
        Assert.True(Glass.IsActive(bar));

        Glass.PreferSolid = true;
        AssertSolid(NTTheme.Get(KnownColor.Window), "asked for");
        Glass.PreferSolid = false;
        Assert.True(Glass.IsActive(bar));

        // The system settings, noticed while something is painted.
        Platform.PrefersReducedTransparency = true;
        Thread.Sleep(1100);
        form.Invalidate(true);
        DoEvents();
        AssertSolid(NTTheme.Get(KnownColor.Window), "less transparency");
        AssertSameAsWhole(form, "solid");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    public void PartialPaints_EqualWholeOnes(float scale)
    {
        Platform.WindowScale = scale;
        Application.SetTheme("ios-light");
        Panel list = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
        for (int i = 0; i < 40; i++)
        {
            list.Controls.Add(new Label { Bounds = new Rectangle(0, i * 24, 380, 24), Text = $"Row {i}", BackColor = Color.FromArgb(i * 37 % 256, i * 11 % 256, 255 - (i * 5)) });
        }

        Button inList = Of(new Button { Bounds = new Rectangle(200, 300, 90, 40), Text = "In list" });
        list.Controls.Add(inList);
        list.Controls.SetChildIndex(inList, 0);
        ToolStrip strip = Strip("Cut", "Copy", "Paste");
        strip.Location = new Point(20, 190);
        Button share = Of(new Button { Bounds = new Rectangle(280, 190, 76, 46), Text = "Share" });
        Label text = new() { Text = "Thicker glass", AutoSize = true, Location = new Point(16, 16) };
        Panel sheet = Of(new Panel { Bounds = new Rectangle(60, 20, 200, 70), Controls = { text } }, GlassMaterial.Sheet);
        using Form form = CreateForm(new Size(400, 260), strip, share, sheet, list);
        form.Show();
        AssertSameAsWhole(form, "first");

        for (int i = 1; i <= 6; i++)
        {
            list.AutoScrollPosition = new Point(0, i * 21);
            AssertSameAsWhole(form, $"scrolled {i}");
        }

        list.Controls[20].BackColor = Color.Orange;
        AssertSameAsWhole(form, "a row");
        list.Controls[11].BackColor = Color.Lime;
        list.Controls[3].BackColor = Color.Black;
        AssertSameAsWhole(form, "rows");
        text.Text = "Other text";
        AssertSameAsWhole(form, "text on the sheet");
        strip.Items[0].Text = "Cut!";
        AssertSameAsWhole(form, "an item");
        share.Location = new Point(160, 170);
        AssertSameAsWhole(form, "moved onto the strip");
        list.AutoScrollPosition = new Point(0, 60);
        AssertSameAsWhole(form, "scrolled back");
        sheet.Size = new Size(150, 60);
        AssertSameAsWhole(form, "smaller");
        share.Visible = false;
        AssertSameAsWhole(form, "hidden");
        Glass.SetMaterial(sheet, GlassMaterial.None);
        AssertSameAsWhole(form, "not glass");
        strip.Dispose();
        AssertSameAsWhole(form, "gone");
    }

    [Fact]
    public void AnimatedGlass_FadesAndMoves_WithItsShadow()
    {
        HeadlessFrameClock clock = new();
        Platform.PrefersReducedMotion = false;
        Platform.AnimationClock = clock;
        AnimationSettings.ThemeAnimationsEnabled = false;
        Application.SetTheme("ios-light");
        Picture picture = new() { Dock = DockStyle.Fill, From = Color.White, To = Color.White, ForeColor = Color.SteelBlue, Stripes = true };
        Label label = new() { Text = "On glass", AutoSize = true, Location = new Point(20, 14) };
        Panel bar = Of(new Panel { Bounds = new Rectangle(60, 60, 200, 46), Controls = { label } });
        using Form form = CreateForm(new Size(320, 200), bar, picture);
        form.Show();
        DoEvents();
        int spread = Spread(WindowOf(form).Surface!, 130, 190, 90);
        bar.Animate(new Animation.Animation("rise", new Keyframe(0) { Opacity = 0, Translate = new PointF(0, 30) })
        {
            Duration = TimeSpan.FromMilliseconds(200),
            Easing = Easing.Linear,
        });
        for (int i = 0; i < 2; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(50));
            DoEvents();
        }

        // Half way: some of the sharp picture is still seen through the glass.
        Bitmap s = Snapshot(form, "Glass_Animated");
        Assert.InRange(Spread(s, 130, 190, 105), spread + 5, 140);
        for (int i = 0; i < 6; i++)
        {
            clock.Advance(TimeSpan.FromMilliseconds(50));
            DoEvents();
        }

        AssertSameAsWhole(form, "after the animation");
        Assert.True(Spread(WindowOf(form).Surface!, 130, 190, 90) <= spread + 1);
    }

    [Fact]
    public void Glass_ChecksItsControl_AndCanBeRemoved()
    {
        using Panel panel = new();
        Assert.Equal(GlassMaterial.None, Glass.GetMaterial(panel));
        Glass.SetMaterial(panel, GlassMaterial.Sheet);
        Glass.SetAppearance(panel, GlassAppearance.Dark);
        Assert.Equal(GlassMaterial.Sheet, Glass.GetMaterial(panel));
        Assert.Equal(GlassAppearance.Dark, Glass.GetAppearance(panel));
        Glass.SetMaterial(panel, GlassMaterial.None);
        Glass.SetAppearance(panel, GlassAppearance.Automatic);
        Assert.Null(panel.NTGlass);

        using Form form = new();
        using ContextMenuStrip menu = new();
        Assert.Throws<ArgumentException>(() => Glass.SetMaterial(form, GlassMaterial.Bar));
        Assert.Throws<ArgumentException>(() => Glass.SetMaterial(menu, GlassMaterial.Bar));
        Assert.Throws<ArgumentNullException>(() => Glass.SetMaterial(null!, GlassMaterial.Bar));
        Assert.Throws<System.ComponentModel.InvalidEnumArgumentException>(() => Glass.SetMaterial(panel, (GlassMaterial)9));

        using GlassProvider provider = new();
        Assert.True(provider.CanExtend(panel));
        Assert.False(provider.CanExtend(form));
        provider.SetGlassMaterial(panel, GlassMaterial.Bar);
        Assert.Equal(GlassMaterial.Bar, provider.GetGlassMaterial(panel));
    }

    [Theory]
    [InlineData("ios-light", false)]
    [InlineData("ios-dark", false)]
    [InlineData("windows11-light", false)]
    [InlineData("ios-light", true)]
    public void Snapshots(string theme, bool large)
    {
        Application.SetTheme(theme);
        Platform.WindowScale = large ? 2f : 1f;
        Control[] Scene(Color from, Color to, Color text)
        {
            ToolStrip strip = Strip("Cut", "Copy", "Paste");
            strip.Location = new Point(16, 262);
            strip.Items.Insert(2, new ToolStripSeparator());
            strip.Width = 200;
            ((ToolStripButton)strip.Items[1]).Checked = true;
            Button share = Of(new Button { Bounds = new Rectangle(268, 262, 76, 46), Text = "Share" });
            Panel sheet = Of(new Panel { Bounds = new Rectangle(74, 24, 212, 76) }, GlassMaterial.Sheet);
            sheet.Controls.Add(new Label { Text = "Panel", AutoSize = true, Location = new Point(14, 14) });
            sheet.Controls.Add(new CheckBox { Text = "Thicker glass for text", AutoSize = true, Location = new Point(14, 40), Checked = true });
            return [strip, share, sheet, new Picture { Dock = DockStyle.Fill, From = from, To = to, ForeColor = text }];
        }

        Panel light = new() { Bounds = new Rectangle(0, 0, 360, 330) }, dark = new() { Bounds = new Rectangle(360, 0, 360, 330) };
        light.Controls.AddRange(Scene(Color.SkyBlue, Color.MistyRose, Color.DarkSlateBlue));
        dark.Controls.AddRange(Scene(Color.MidnightBlue, Color.Black, Color.Gold));
        using Form form = CreateForm(new Size(720, 330), light, dark);
        form.Font = new Font("DejaVu Sans", 9);
        form.Show();
        Snapshot(form, $"Glass_{theme}{(large ? "_2x" : "")}");
        Assert.Equal(theme != "windows11-light", Glass.IsActive(light.Controls[0]));
        Assert.Equal(theme != "windows11-light", Glass.IsDark(dark.Controls[0]));
        Assert.False(Glass.IsDark(light.Controls[0]));
        AssertSameAsWhole(form, theme);
    }
}
