// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Text;

namespace System.Windows.Forms.Tests;

/// <summary>
///  Icons made for light backgrounds on a dark theme (NTDarkIcons): their dark gray strokes, invisible on the dark
///  backgrounds (most of the icons of the Wisej Theme Builder in windows11-dark), are drawn light; colored parts,
///  pictures and icons made for dark backgrounds are left alone.
/// </summary>
public class DarkIconTests : HeadlessTest
{
    // The ink of a line icon, a little warm so that it is not confused with text: gray enough (saturation 0.2) and
    // dark (lightness 0.16). Its lightness inverted: (223, 215, 207).
    private static readonly Color Ink = Color.FromArgb(48, 40, 32);
    private static readonly Color LightInk = Color.FromArgb(223, 215, 207);
    private static readonly Color Yellow = Color.FromArgb(240, 192, 0);

    /// <summary>A 16x16 (or <paramref name="size"/>) icon: a frame of <paramref name="stroke"/> around a yellow square, on transparent pixels.</summary>
    private static Bitmap LineArt(Color stroke, bool opaque = false, int size = 16)
    {
        Bitmap bitmap = new(size, size, PixelFormat.Format32bppArgb);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool inFrame = x >= 2 && x <= size - 3 && y >= 2 && y <= size - 3;
                bool onFrame = inFrame && (x == 2 || x == size - 3 || y == 2 || y == size - 3);
                bool inner = x >= 5 && x <= size - 6 && y >= 5 && y <= size - 6;
                bitmap.SetPixel(x, y, onFrame ? stroke : inner ? Yellow : opaque ? Color.White : Color.Transparent);
            }
        }

        return bitmap;
    }

    [Fact]
    public void InvertLightness_KeepsHueSaturationAndAlpha()
    {
        Assert.Equal(Color.White.ToArgb(), NTDarkIcons.InvertLightness(Color.Black.ToArgb()));
        Assert.Equal(Color.Black.ToArgb(), NTDarkIcons.InvertLightness(Color.White.ToArgb()));
        Assert.Equal(Color.FromArgb(222, 222, 222).ToArgb(), NTDarkIcons.InvertLightness(Color.FromArgb(33, 33, 33).ToArgb()));
        Assert.Equal(LightInk.ToArgb(), NTDarkIcons.InvertLightness(Ink.ToArgb()));

        // A blue keeps its hue and chroma: every channel moves by 255 - (max + min).
        Assert.Equal(Color.FromArgb(40, 160, 255).ToArgb(), NTDarkIcons.InvertLightness(Color.FromArgb(0, 120, 215).ToArgb()));
        Assert.Equal(Color.FromArgb(128, 222, 222, 222).ToArgb(), NTDarkIcons.InvertLightness(Color.FromArgb(128, 33, 33, 33).ToArgb()));
    }

    [Fact]
    public void Adapt_LineArt_DrawsTheInkLight_AndKeepsTheColoredParts()
    {
        using Bitmap icon = LineArt(Ink);
        Bitmap adapted = Assert.IsType<Bitmap>(NTDarkIcons.Adapt(icon));
        Assert.NotSame(icon, adapted);
        Assert.Equal(LightInk.ToArgb(), adapted.GetPixel(2, 8).ToArgb());
        Assert.Equal(Yellow.ToArgb(), adapted.GetPixel(7, 7).ToArgb());
        Assert.Equal(0, adapted.GetPixel(0, 0).A);

        // Cached by content: another bitmap with the same pixels (an image list hands out copies) gets the same copy.
        using Bitmap same = LineArt(Ink);
        Assert.Same(adapted, NTDarkIcons.Adapt(same));
    }

    public static TheoryData<string> LeftAlone => ["picture", "made for dark backgrounds", "colored", "large"];

    [Theory]
    [MemberData(nameof(LeftAlone))]
    public void Adapt_LeavesPicturesAndOtherIconsAlone(string kind)
    {
        using Bitmap image = kind switch
        {
            "picture" => LineArt(Ink, opaque: true),
            "made for dark backgrounds" => LineArt(Color.FromArgb(230, 230, 230)),
            "colored" => LineArt(Color.FromArgb(0, 120, 215)),
            _ => LineArt(Ink, size: NTDarkIcons.MaxSize + 16),
        };

        Assert.Same(image, NTDarkIcons.Adapt(image));
    }

    [Fact]
    public void AppliesTo_DarkThemes_OnDarkBackgrounds_UnlessTheMetricIsOff()
    {
        Application.SetTheme("windows11-light");
        Assert.False(NTDarkIcons.AppliesTo(SystemColors.Control));
        Assert.False(NTDarkIcons.AppliesTo(Color.Black));

        Application.SetTheme("windows11-dark");
        Assert.True(NTDarkIcons.AppliesTo(SystemColors.Control));
        Assert.True(NTDarkIcons.AppliesTo(SystemColors.Window));
        Assert.True(NTDarkIcons.AppliesTo(Color.Transparent));
        Assert.False(NTDarkIcons.AppliesTo(Color.White));

        // An application that ships icons for dark backgrounds turns it off in its theme.
        using MemoryStream theme = new(Encoding.UTF8.GetBytes(
            """{ "name": "dark-own-icons", "base": "windows11-dark", "dark": true, "metrics": { "Icon.DarkAdapt": 0 } }"""));
        Application.SetTheme(theme);
        Assert.True(NTTheme.IsDark);
        Assert.False(NTDarkIcons.AppliesTo(SystemColors.Control));
    }

    /// <summary>
    ///  The icons of a tool strip button, a tree node, a tab and a list view item: light ink in windows11-dark, the ink
    ///  as it is in windows11-light. The application's own <see cref="ImageList.Draw(Graphics, int, int, int)"/> draws
    ///  the image unchanged in both.
    /// </summary>
    [Theory]
    [InlineData("windows11-light")]
    [InlineData("windows11-dark")]
    public void Controls_DrawTheirIconsForTheTheme(string themeName)
    {
        Application.SetTheme(themeName);
        bool dark = themeName.EndsWith("dark", StringComparison.Ordinal);
        using ImageList images = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.Add(LineArt(Ink));

        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(400, 300) };
        ToolStrip strip = new() { GripStyle = ToolStripGripStyle.Hidden };
        strip.Items.Add(new ToolStripButton { DisplayStyle = ToolStripItemDisplayStyle.Image, Image = LineArt(Ink) });
        TreeView tree = new() { Location = new Point(0, 40), Size = new Size(190, 100), ImageList = images };
        tree.Nodes.Add(new TreeNode("Node") { ImageIndex = 0, SelectedImageIndex = 0 });
        TabControl tabs = new() { Location = new Point(200, 40), Size = new Size(190, 100), ImageList = images };
        tabs.TabPages.Add(new TabPage("Tab") { ImageIndex = 0 });
        ListView list = new() { Location = new Point(0, 150), Size = new Size(190, 100), View = View.SmallIcon, SmallImageList = images };
        list.Items.Add(new ListViewItem("Item", 0));
        form.Controls.AddRange([strip, tree, tabs, list]);
        form.Show();
        Bitmap surface = Snapshot(form, $"DarkIcons_{themeName}");

        Rectangle window = WindowOf(form).Bounds;
        foreach (Control control in new Control[] { strip, tree, tabs, list })
        {
            Point origin = control.PointToScreen(Point.Empty);
            Rectangle area = new(origin.X - window.X, origin.Y - window.Y, control.Width, control.Height);
            int ink = Count(surface, area, Ink);
            int light = Count(surface, area, LightInk);
            Assert.True(dark ? light >= 20 && ink == 0 : ink >= 20 && light == 0, $"{control.GetType().Name}: {ink} ink pixels, {light} light ink pixels");
        }

        using Bitmap own = new(16, 16, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(own))
        {
            images.Draw(g, 0, 0, 0);
        }

        Assert.Equal(Ink.ToArgb(), own.GetPixel(2, 8).ToArgb());
    }

    /// <summary>
    ///  Disabled tool strip icons on dark themes: a dim gray that stays visible, whatever the color of the icon. The
    ///  dark mode matrix of upstream drew a blue icon (the Theme Builder's Save button) black, invisible on the tool
    ///  strips of ios-dark and react-dark; a dark line icon is made light first, then dimmed below the enabled one.
    /// </summary>
    [Theory]
    [InlineData("windows11-dark")]
    [InlineData("ios-dark")]
    [InlineData("react-dark")]
    public void DisabledIcons_StayVisibleOnDarkToolStrips(string themeName)
    {
        Application.SetTheme(themeName);
        using Form form = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ClientSize = new Size(200, 60) };
        ToolStrip strip = new() { GripStyle = ToolStripGripStyle.Hidden, RenderMode = ToolStripRenderMode.System };
        ToolStripButton blue = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, Image = LineArt(Color.FromArgb(0, 93, 186)), Enabled = false };
        ToolStripButton inkDisabled = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, Image = LineArt(Ink), Enabled = false };
        ToolStripButton inkEnabled = new() { DisplayStyle = ToolStripItemDisplayStyle.Image, Image = LineArt(Ink) };
        strip.Items.AddRange([blue, inkDisabled, inkEnabled]);
        form.Controls.Add(strip);
        form.Show();
        Bitmap surface = Snapshot(form, $"DarkIcons_Disabled_{themeName}");

        Rectangle window = WindowOf(form).Bounds;
        float Frame(ToolStripItem item)
        {
            // The left stroke of the frame, in the middle of the icon (2 pixels into the 16x16 image).
            Point at = strip.PointToScreen(new Point(item.Bounds.X + ((item.Width - 16) / 2) + 2, item.Bounds.Y + (item.Height / 2)));
            return surface.GetPixel(at.X - window.X, at.Y - window.Y).GetBrightness();
        }

        Point corner = strip.PointToScreen(new Point(blue.Bounds.X + 1, blue.Bounds.Y + 1));
        float background = surface.GetPixel(corner.X - window.X, corner.Y - window.Y).GetBrightness();
        Assert.True(Frame(blue) - background >= 0.15f, $"disabled blue {Frame(blue)} on {background}");
        Assert.True(Frame(inkDisabled) - background >= 0.15f, $"disabled ink {Frame(inkDisabled)} on {background}");
        Assert.True(Frame(inkEnabled) - Frame(inkDisabled) >= 0.2f, $"enabled {Frame(inkEnabled)}, disabled {Frame(inkDisabled)}");
    }

    private static int Count(Bitmap surface, Rectangle area, Color color)
    {
        int count = 0;
        for (int y = Math.Max(0, area.Top); y < Math.Min(surface.Height, area.Bottom); y++)
        {
            for (int x = Math.Max(0, area.Left); x < Math.Min(surface.Width, area.Right); x++)
            {
                if (surface.GetPixel(x, y).ToArgb() == color.ToArgb())
                {
                    count++;
                }
            }
        }

        return count;
    }
}
