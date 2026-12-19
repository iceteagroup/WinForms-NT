// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Imaging;
using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

public class LabelTests : HeadlessTest
{
    private static Form CreateForm(int width = 420, int height = 240)
        => new()
        {
            FormBorderStyle = FormBorderStyle.None,
            ClientSize = new Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 100),
        };

    private static int CountPixels(Bitmap bitmap, Rectangle area, Func<Color, bool> predicate)
    {
        int count = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                if (predicate(bitmap.GetPixel(x, y)))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private static bool IsDark(Color c) => c.R + c.G + c.B < 250;

    [Fact]
    public void AutoSize_FitsTheText_AndFollowsTextChanges()
    {
        using Form form = CreateForm();
        Label label = new() { Location = new Point(10, 10), AutoSize = true, Text = "Hello", UseCompatibleTextRendering = false };
        form.Controls.Add(label);
        form.Show();
        DoEvents();

        Size text = TextRenderer.MeasureText("Hello", label.Font);
        Assert.Equal(label.PreferredSize, label.Size);
        Assert.Equal(text.Width, label.Width);
        Assert.Equal(text.Height, label.Height);

        int width = label.Width;
        label.Text = "Hello, a longer text";
        DoEvents();
        Assert.True(label.Width > width);
        Assert.Equal(label.PreferredSize, label.Size);

        // Padding and borders add to the preferred size.
        label.Padding = new Padding(4);
        Assert.Equal(TextRenderer.MeasureText(label.Text, label.Font).Width + 8, label.Width);
        label.BorderStyle = BorderStyle.FixedSingle;
        Assert.Equal(TextRenderer.MeasureText(label.Text, label.Font).Width + 10, label.Width);
        Assert.Equal(label.Width - 2, label.ClientSize.Width);
    }

    [Fact]
    public void DefaultSize_And_NoAutoSize()
    {
        using Label label = new() { Text = "Some text" };
        Assert.Equal(new Size(100, 23), label.Size);
        Assert.False(label.AutoSize);
        Assert.False(label.TabStop);
        Assert.Equal(FlatStyle.Standard, label.FlatStyle);
        Assert.True(label.UseMnemonic);
        Assert.Equal(ContentAlignment.TopLeft, label.TextAlign);
    }

    [Fact]
    public void Borders_AreInTheNonClientArea()
    {
        using Form form = CreateForm();
        Label single = new() { Bounds = new Rectangle(10, 10, 100, 30), BorderStyle = BorderStyle.FixedSingle, Text = "Single" };
        Label sunken = new() { Bounds = new Rectangle(10, 50, 100, 30), BorderStyle = BorderStyle.Fixed3D, Text = "Sunken" };
        form.Controls.AddRange([single, sunken]);
        form.Show();

        Assert.Equal(new Size(98, 28), single.ClientSize);
        Assert.Equal(new Size(98, 28), sunken.ClientSize);

        Bitmap s = Snapshot(form, "Label_Borders");
        Assert.Equal(NTTheme.Resolve(SystemColors.WindowFrame).ToArgb(), s.GetPixel(10, 20).ToArgb());
        Assert.Equal(NTTheme.Resolve(SystemColors.ControlDark).ToArgb(), s.GetPixel(10, 60).ToArgb());
        Assert.Equal(NTTheme.Resolve(SystemColors.ControlLightLight).ToArgb(), s.GetPixel(109, 60).ToArgb());

        sunken.BorderStyle = BorderStyle.None;
        Assert.Equal(new Size(100, 30), sunken.ClientSize);
    }

    [Theory]
    [InlineData(ContentAlignment.TopLeft)]
    [InlineData(ContentAlignment.MiddleCenter)]
    [InlineData(ContentAlignment.BottomRight)]
    public void TextAlign_PlacesTheText(ContentAlignment align)
    {
        using Form form = CreateForm(200, 100);
        form.BackColor = Color.White;
        Label label = new() { Bounds = new Rectangle(0, 0, 200, 100), Text = "Mi", TextAlign = align };
        form.Controls.Add(label);
        form.Show();
        Bitmap s = Snapshot(form, $"Label_TextAlign_{align}");

        Rectangle ink = InkBounds(s, new Rectangle(0, 0, 200, 100));
        Assert.False(ink.IsEmpty);
        int cx = ink.Left + ink.Width / 2, cy = ink.Top + ink.Height / 2;
        switch (align)
        {
            case ContentAlignment.TopLeft:
                Assert.True(cx < 40 && cy < 30, ink.ToString());
                break;
            case ContentAlignment.MiddleCenter:
                Assert.InRange(cx, 85, 115);
                Assert.InRange(cy, 40, 60);
                break;
            case ContentAlignment.BottomRight:
                Assert.True(cx > 160 && cy > 70, ink.ToString());
                break;
        }
    }

    private static Rectangle InkBounds(Bitmap s, Rectangle area)
    {
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                if (IsDark(s.GetPixel(x, y)))
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        return right < 0 ? Rectangle.Empty : Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    [Fact]
    public void UseMnemonic_HidesOrShowsTheAmpersand()
    {
        using Form form = CreateForm(200, 60);
        form.BackColor = Color.White;
        Label mnemonic = new() { Bounds = new Rectangle(0, 0, 200, 30), Text = "&&" };
        Label literal = new() { Bounds = new Rectangle(0, 30, 200, 30), Text = "&&", UseMnemonic = false };
        form.Controls.AddRange([mnemonic, literal]);
        form.Show();
        Bitmap s = Snapshot(form, "Label_UseMnemonic");

        // "&&" is one ampersand with mnemonics, two without.
        int one = InkBounds(s, new Rectangle(0, 0, 200, 30)).Width;
        int two = InkBounds(s, new Rectangle(0, 30, 200, 30)).Width;
        Assert.True(two > one * 3 / 2, $"{one} {two}");

        // The preferred width follows.
        Assert.True(literal.PreferredWidth > mnemonic.PreferredWidth);
    }

    [Fact]
    public void Mnemonic_FocusesTheNextControl()
    {
        using Form form = CreateForm();
        Label label = new() { Location = new Point(10, 10), Text = "&Name:", AutoSize = true, TabIndex = 0 };
        TextBox box = new() { Location = new Point(80, 10), TabIndex = 1 };
        TextBox other = new() { Location = new Point(10, 60), TabIndex = 2 };
        form.Controls.AddRange([label, box, other]);
        form.Show();
        other.Focus();
        DoEvents();
        Assert.True(other.Focused);

        WindowOf(form).KeyPress(Keys.Alt | Keys.N);
        DoEvents();
        Assert.True(box.Focused);

        // Without UseMnemonic, Alt+N does nothing.
        other.Focus();
        label.UseMnemonic = false;
        WindowOf(form).KeyPress(Keys.Alt | Keys.N);
        DoEvents();
        Assert.True(other.Focused);
    }

    [Fact]
    public void AutoEllipsis_ShowsTheWholeTextInATooltip()
    {
        using Form form = CreateForm();
        Label label = new() { Bounds = new Rectangle(10, 10, 60, 20), Text = "A text much longer than the label", AutoEllipsis = true, UseCompatibleTextRendering = false };
        Label fits = new() { Bounds = new Rectangle(10, 40, 300, 20), Text = "Short", AutoEllipsis = true, UseCompatibleTextRendering = false };
        form.Controls.AddRange([label, fits]);
        form.Show();
        Bitmap s = Snapshot(form, "Label_AutoEllipsis");

        HeadlessWindow window = WindowOf(form);
        window.MouseMove(20, 15);
        DoEvents();
        ToolTip tip = label.NTAutoEllipsisToolTip!;
        Assert.NotNull(tip);
        Assert.Equal(label, tip.NTCurrentTool);
        Assert.Equal("A text much longer than the label", ((ToolTip.NTToolTipWindow)tip.NTTipWindow!).TipText);
        Snapshot(tip.NTTipWindow!, "Label_AutoEllipsis_ToolTip");

        // Leaving hides it; a label whose text fits shows no tip.
        window.MouseMove(20, 45);
        DoEvents();
        Assert.Null(tip.NTCurrentTool);
        Assert.Null(fits.NTAutoEllipsisToolTip!.NTCurrentTool);

        // The ellipsis is drawn: the ink stays inside the label.
        Assert.True(InkBounds(s, new Rectangle(70, 10, 100, 20)).IsEmpty);
    }

    [Fact]
    public void Image_And_ImageList_ArePainted()
    {
        using Form form = CreateForm(300, 80);
        form.BackColor = Color.White;
        using Bitmap red = new(16, 16, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(red))
        {
            g.Clear(Color.Red);
        }

        using ImageList list = new() { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        using Bitmap blue = new(16, 16, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(blue))
        {
            g.Clear(Color.Blue);
        }

        list.Images.Add("blue", blue);

        Label image = new() { Bounds = new Rectangle(0, 0, 100, 40), Image = red, ImageAlign = ContentAlignment.MiddleLeft, Text = "Image", TextAlign = ContentAlignment.MiddleRight };
        Label fromList = new() { Bounds = new Rectangle(100, 0, 100, 40), ImageList = list, ImageKey = "blue", ImageAlign = ContentAlignment.MiddleCenter };
        Label disabled = new() { Bounds = new Rectangle(200, 0, 100, 40), Image = red, ImageAlign = ContentAlignment.MiddleCenter, Enabled = false };
        form.Controls.AddRange([image, fromList, disabled]);
        form.Show();
        Bitmap s = Snapshot(form, "Label_Images");

        // CalcImageRenderBounds: x + 2, centered vertically.
        Assert.Equal(Color.Red.ToArgb(), s.GetPixel(2 + 8, 20).ToArgb());
        Assert.Equal(Color.White.ToArgb(), s.GetPixel(1, 20).ToArgb());
        Assert.Equal(Color.Blue.ToArgb(), s.GetPixel(150, 20).ToArgb());
        Assert.NotEqual(Color.Red.ToArgb(), s.GetPixel(250, 20).ToArgb());
        Assert.NotEqual(Color.White.ToArgb(), s.GetPixel(250, 20).ToArgb());
        Assert.Equal("blue", fromList.ImageKey);
    }

    [Fact]
    public void FlatStyleSystem_PaintsLikeTheStaticControl()
    {
        using Form form = CreateForm(200, 60);
        form.BackColor = Color.White;
        Label label = new() { Bounds = new Rectangle(0, 0, 200, 60), Text = "System", FlatStyle = FlatStyle.System, TextAlign = ContentAlignment.MiddleRight, BackColor = Color.LightYellow };
        form.Controls.Add(label);
        form.Show();
        Assert.False(label.OwnerDraw);
        Bitmap s = Snapshot(form, "Label_FlatStyleSystem");

        // The background is painted, the text is right-aligned and at the top (SS_RIGHT has no vertical alignment).
        Assert.Equal(Color.LightYellow.ToArgb(), s.GetPixel(5, 50).ToArgb());
        Rectangle ink = InkBounds(s, new Rectangle(0, 0, 200, 60));
        Assert.True(ink.Right > 190 && ink.Top < 10, ink.ToString());

        label.FlatStyle = FlatStyle.Flat;
        Assert.True(label.OwnerDraw);
    }

    [Fact]
    public void UseCompatibleTextRendering_BothPathsPaint()
    {
        using Form form = CreateForm(200, 60);
        form.BackColor = Color.White;
        Label gdi = new() { Bounds = new Rectangle(0, 0, 200, 30), Text = "TextRenderer", UseCompatibleTextRendering = false };
        Label gdiPlus = new() { Bounds = new Rectangle(0, 30, 200, 30), Text = "Graphics.DrawString", UseCompatibleTextRendering = true };
        form.Controls.AddRange([gdi, gdiPlus]);
        form.Show();
        Bitmap s = Snapshot(form, "Label_CompatibleTextRendering");
        Assert.True(CountPixels(s, new Rectangle(0, 0, 200, 30), IsDark) > 20);
        Assert.True(CountPixels(s, new Rectangle(0, 30, 200, 30), IsDark) > 20);

        // GDI+ measuring adds the Everett padding.
        gdiPlus.AutoSize = true;
        Assert.True(gdiPlus.Height > TextRenderer.MeasureText(gdiPlus.Text, gdiPlus.Font).Height);
    }

    // ------------------------------------------------------------------------------------------------------------
    // LinkLabel
    // ------------------------------------------------------------------------------------------------------------

    [Fact]
    public void LinkLabel_HoverShowsTheHandCursor_AndClickRaisesLinkClicked()
    {
        using Form form = CreateForm();
        form.BackColor = Color.White;
        LinkLabel link = new() { Location = new Point(10, 10), AutoSize = true, Text = "Visit the site", LinkArea = new LinkArea(10, 4) };
        form.Controls.Add(link);
        form.Show();
        DoEvents();

        LinkLabel.Link? clicked = null;
        link.LinkClicked += (s, e) => clicked = e.Link;

        HeadlessWindow window = WindowOf(form);

        // "Visit the " is not a link: default cursor.
        window.MouseMove(14, 18);
        DoEvents();
        Assert.NotEqual(Cursors.Hand, NTWindowManager.CurrentCursor);

        // Over "site": the hand cursor.
        Rectangle linkBounds = LinkBounds(link, link.Links[0]);
        Point p = new(10 + linkBounds.X + linkBounds.Width / 2, 10 + linkBounds.Y + linkBounds.Height / 2);
        window.MouseMove(p.X, p.Y);
        DoEvents();
        Assert.Equal(Cursors.Hand, NTWindowManager.CurrentCursor);
        Assert.Equal(Cursors.Hand, link.NTCurrentCursor);

        window.MouseDown(p.X, p.Y);
        window.MouseUp(p.X, p.Y);
        DoEvents();
        Assert.Same(link.Links[0], clicked);
        Assert.Equal(new LinkArea(10, 4), link.LinkArea);

        link.LinkVisited = true;
        Bitmap s = Snapshot(form, "LinkLabel_Visited");
        Assert.True(CountPixels(s, new Rectangle(10 + linkBounds.X, 10 + linkBounds.Y, linkBounds.Width, linkBounds.Height),
            c => Math.Abs(c.R - link.VisitedLinkColor.R) < 40 && Math.Abs(c.B - link.VisitedLinkColor.B) < 40 && c.G < 120) > 5);

        // Leaving the link restores the cursor.
        window.MouseMove(300, 200);
        DoEvents();
        Assert.Null(GetOverrideCursor(link));
    }

    private static Cursor? GetOverrideCursor(LinkLabel link)
        => (Cursor?)typeof(LinkLabel).GetProperty("OverrideCursor", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic)!.GetValue(link);

    /// <summary>The bounds of a link, from the probe of <c>PointInLink</c>.</summary>
    private static Rectangle LinkBounds(LinkLabel label, LinkLabel.Link link)
    {
        Reflection.MethodInfo pointInLink = typeof(LinkLabel).GetMethod("PointInLink", Reflection.BindingFlags.Instance | Reflection.BindingFlags.NonPublic)!;
        int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
        for (int y = 0; y < label.ClientSize.Height; y++)
        {
            for (int x = 0; x < label.ClientSize.Width; x++)
            {
                if (pointInLink.Invoke(label, [x, y]) == link)
                {
                    left = Math.Min(left, x);
                    top = Math.Min(top, y);
                    right = Math.Max(right, x);
                    bottom = Math.Max(bottom, y);
                }
            }
        }

        Assert.True(right >= 0, "The link has no area.");
        return Rectangle.FromLTRB(left, top, right + 1, bottom + 1);
    }

    [Fact]
    public void LinkLabel_Keyboard_TabsBetweenLinks_AndEnterClicks()
    {
        using Form form = CreateForm();
        TextBox before = new() { Location = new Point(10, 100), TabIndex = 0 };
        LinkLabel links = new() { Location = new Point(10, 10), AutoSize = true, Text = "One Two Three", TabIndex = 1 };
        links.Links.Clear();
        links.Links.Add(0, 3, "one");
        links.Links.Add(8, 5, "three");
        TextBox after = new() { Location = new Point(120, 100), TabIndex = 2 };
        form.Controls.AddRange([before, links, after]);
        form.Show();
        before.Focus();
        DoEvents();

        List<object?> clicked = [];
        links.LinkClicked += (s, e) => clicked.Add(e.Link?.LinkData);

        HeadlessWindow window = WindowOf(form);
        window.KeyPress(Keys.Tab);
        DoEvents();
        Assert.True(links.Focused);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(["one"], clicked);

        // Tab moves to the next link, then out of the label.
        window.KeyPress(Keys.Tab);
        DoEvents();
        Assert.True(links.Focused);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(["one", "three"], clicked);
        Snapshot(form, "LinkLabel_FocusedLink");

        window.KeyPress(Keys.Tab);
        DoEvents();
        Assert.True(after.Focused);

        // Shift+Tab comes back to the last link.
        window.KeyPress(Keys.Shift | Keys.Tab);
        DoEvents();
        Assert.True(links.Focused);
        window.KeyPress(Keys.Enter);
        DoEvents();
        Assert.Equal(["one", "three", "three"], clicked);
    }

    [Fact]
    public void LinkLabel_LinkBehavior_And_Colors()
    {
        using Form form = CreateForm(320, 120);
        form.BackColor = Color.White;
        LinkLabel always = new() { Location = new Point(10, 10), AutoSize = true, Text = "Always underlined", LinkBehavior = LinkBehavior.AlwaysUnderline };
        LinkLabel never = new() { Location = new Point(10, 40), AutoSize = true, Text = "Never underlined", LinkBehavior = LinkBehavior.NeverUnderline, LinkColor = Color.Green };
        LinkLabel disabled = new() { Location = new Point(10, 70), AutoSize = true, Text = "Disabled link" };
        disabled.Links[0].Enabled = false;
        form.Controls.AddRange([always, never, disabled]);
        form.Show();
        Bitmap s = Snapshot(form, "LinkLabel_Behavior");

        Assert.Equal(Color.Blue, always.LinkColor);
        Assert.Equal(Color.Red, always.ActiveLinkColor);
        Assert.True(CountPixels(s, new Rectangle(always.Bounds.X, always.Bounds.Y, always.Width, always.Height), c => c.B > 200 && c.R < 80 && c.G < 80) > 30);
        Assert.True(CountPixels(s, new Rectangle(never.Bounds.X, never.Bounds.Y, never.Width, never.Height), c => c.G > 90 && c.R < 60 && c.B < 60) > 30);

        // The underline: a full row of link color under "Always underlined" but not under "Never underlined".
        Assert.True(MaxRowRun(s, always.Bounds, c => c.B > 200 && c.R < 220 && c.G < 220) > always.Width / 2);
        Assert.True(MaxRowRun(s, never.Bounds, c => c.G > 90 && c.R < 60 && c.B < 60) < never.Width / 3);
    }

    private static int MaxRowRun(Bitmap s, Rectangle area, Func<Color, bool> predicate)
    {
        int best = 0;
        for (int y = area.Top; y < area.Bottom; y++)
        {
            int run = 0;
            for (int x = area.Left; x < area.Right; x++)
            {
                run = predicate(s.GetPixel(x, y)) ? run + 1 : 0;
                best = Math.Max(best, run);
            }
        }

        return best;
    }

    [Fact]
    public void LinkLabel_ActiveColor_WhileThePointerIsDown()
    {
        using Form form = CreateForm(200, 60);
        form.BackColor = Color.White;
        LinkLabel link = new() { Location = new Point(10, 10), AutoSize = true, Text = "Press me" };
        form.Controls.Add(link);
        form.Show();
        DoEvents();

        HeadlessWindow window = WindowOf(form);
        window.MouseDown(20, 18);
        Bitmap s = Snapshot(form, "LinkLabel_Active");
        Assert.True(CountPixels(s, link.Bounds, c => c.R > 200 && c.G < 80 && c.B < 80) > 20);
        window.MouseUp(20, 18);
    }

    /// <summary>
    ///  The default link colors follow dark themes (Application.SetTheme), as dark mode (SetColorMode): light blue,
    ///  purple and red, instead of the blue and purple of Internet Explorer, hard to read on a dark background.
    /// </summary>
    [Theory]
    [InlineData("windows11-light", false)]
    [InlineData("windows11-dark", true)]
    [InlineData("bootstrap-dark", true)]
    public void LinkColors_FollowDarkThemes(string theme, bool dark)
    {
        Application.SetTheme(theme);
        using LinkLabel link = new();
        using ToolStripLabel label = new() { IsLink = true };
        Assert.Equal(dark ? Color.FromArgb(102, 178, 255) : Color.Blue, link.LinkColor);
        Assert.Equal(dark ? Color.FromArgb(200, 162, 255) : Color.Purple, link.VisitedLinkColor);
        Assert.Equal(dark ? Color.FromArgb(255, 128, 128) : Color.Red, link.ActiveLinkColor);
        Assert.Equal(link.LinkColor, label.LinkColor);
        Assert.Equal(link.VisitedLinkColor, label.VisitedLinkColor);
        Assert.Equal(link.ActiveLinkColor, label.ActiveLinkColor);
    }
}
