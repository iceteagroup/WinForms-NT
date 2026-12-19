// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Windows.Forms.Platform.Headless;

namespace System.Windows.Forms.Tests;

/// <summary>
///  HiDPI rendering: a window whose <see cref="Platform.IPlatformWindow.Scale"/> is not 1 gets a back buffer of its
///  logical size times the scale, painted through a scale transform, while bounds and input stay in logical units.
///  Also the services for touch backends (pan targets, text editing state).
/// </summary>
public class DeviceScaleTests : HeadlessTest
{
    private static Form CreateForm(Size clientSize, params Control[] controls)
    {
        Form form = new()
        {
            FormBorderStyle = FormBorderStyle.None,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(0, 0),
            ClientSize = clientSize,
            BackColor = Color.White,
        };
        form.Controls.AddRange(controls);
        form.Show();
        DoEvents();
        return form;
    }

    private static bool IsColor(Color actual, Color expected) => actual.ToArgb() == expected.ToArgb();

    [Fact]
    public void Scale2_SurfaceIsTwiceTheLogicalSize_AndFillsCoverTheScaledPixels()
    {
        Platform.WindowScale = 2f;
        Panel red = new() { Bounds = new Rectangle(10, 10, 20, 20), BackColor = Color.Red };
        using Form form = CreateForm(new Size(100, 80), red);

        Bitmap surface = WindowOf(form).Surface!;
        Assert.Equal(new Size(200, 160), surface.Size);
        Assert.Equal(new Size(100, 80), form.ClientSize);
        Assert.Equal(new Rectangle(10, 10, 20, 20), red.Bounds);

        Assert.True(IsColor(surface.GetPixel(20, 20), Color.Red));
        Assert.True(IsColor(surface.GetPixel(59, 59), Color.Red));
        Assert.True(IsColor(surface.GetPixel(19, 19), Color.White));
        Assert.True(IsColor(surface.GetPixel(60, 60), Color.White));
        Assert.True(IsColor(surface.GetPixel(199, 159), Color.White));
    }

    [Fact]
    public void Scale2_TextIsRasterizedAtTheDeviceResolution()
    {
        Font font = new("Segoe UI", 12f);
        Label label = new() { Text = "Crisp text @ 2x — Wg", Font = font, AutoSize = true, Location = new Point(4, 4), ForeColor = Color.Black };

        Platform.WindowScale = 1f;
        using Form form1 = CreateForm(new Size(200, 40), label);
        using Bitmap surface1 = (Bitmap)WindowOf(form1).Surface!.Clone();
        Assert.Equal(new Size(200, 40), surface1.Size);
        form1.Close();
        DoEvents();

        Platform.WindowScale = 2f;
        Label label2 = new() { Text = label.Text, Font = font, AutoSize = true, Location = new Point(4, 4), ForeColor = Color.Black };
        using Form form2 = CreateForm(new Size(200, 40), label2);
        Bitmap surface2 = WindowOf(form2).Surface!;
        Assert.Equal(new Size(400, 80), surface2.Size);
        Assert.Equal(label.Size, label2.Size);

        // An upscaled 1x frame would be made of uniform 2x2 blocks; text rendered at 2x has detail inside them.
        int blocksWithDetail = 0;
        int inked = 0;
        for (int y = 0; y < 80; y += 2)
        {
            for (int x = 0; x < 400; x += 2)
            {
                int a = surface2.GetPixel(x, y).ToArgb();
                bool uniform = a == surface2.GetPixel(x + 1, y).ToArgb() && a == surface2.GetPixel(x, y + 1).ToArgb() && a == surface2.GetPixel(x + 1, y + 1).ToArgb();
                if (!uniform)
                {
                    blocksWithDetail++;
                }

                if (surface2.GetPixel(x, y).R < 128)
                {
                    inked++;
                }
            }
        }

        Assert.True(inked > 20, $"text drawn ({inked} dark pixels)");
        Assert.True(blocksWithDetail > 50, $"{blocksWithDetail} 2x2 blocks with detail");

        // Same glyph extent as at 1x, in logical units: the dark pixels of the 2x surface span twice the columns.
        static (int Min, int Max) InkColumns(Bitmap b)
        {
            int min = int.MaxValue, max = -1;
            for (int x = 0; x < b.Width; x++)
            {
                for (int y = 0; y < b.Height; y++)
                {
                    if (b.GetPixel(x, y).R < 128)
                    {
                        min = Math.Min(min, x);
                        max = Math.Max(max, x);
                        break;
                    }
                }
            }

            return (min, max);
        }

        (int min1, int max1) = InkColumns(surface1);
        (int min2, int max2) = InkColumns(surface2);
        Assert.InRange(min2, min1 * 2 - 3, min1 * 2 + 3);
        Assert.InRange(max2, max1 * 2 - 4, max1 * 2 + 4);
    }

    [Fact]
    public void FractionalScale_PartialRepaintsMatchTheFullPaint()
    {
        // Android phones have densities like 2.625: the edges of a logical rectangle fall inside device pixels.
        Platform.WindowScale = 2.625f;
        Panel bordered = new() { Bounds = new Rectangle(7, 9, 61, 33), BorderStyle = BorderStyle.FixedSingle, BackColor = Color.SeaGreen };
        Panel sunken = new() { Bounds = new Rectangle(7, 50, 61, 23), BorderStyle = BorderStyle.Fixed3D, BackColor = Color.SteelBlue };
        Label text = new() { Bounds = new Rectangle(75, 9, 60, 23), Text = "Seams?", BorderStyle = BorderStyle.FixedSingle };
        using Form form = CreateForm(new Size(140, 80), bordered, sunken, text);
        Bitmap surface = WindowOf(form).Surface!;
        Assert.Equal(new Size(368, 210), surface.Size);
        using Bitmap full = (Bitmap)surface.Clone();

        // Repaint thin strips (like a blinking caret) at many logical positions: nothing may change.
        for (int x = 0; x < 140; x += 3)
        {
            form.Invalidate(new Rectangle(x, 0, 1, 80), true);
            DoEvents();
        }

        for (int y = 0; y < 80; y += 3)
        {
            form.Invalidate(new Rectangle(0, y, 140, 1), true);
            DoEvents();
        }

        surface = WindowOf(form).Surface!;
        Assert.Equal(Color.SeaGreen.ToArgb(), surface.GetPixel(100, 60).ToArgb());
        Assert.Equal(Color.SteelBlue.ToArgb(), surface.GetPixel(100, 160).ToArgb());
        Assert.Equal(Color.White.ToArgb(), surface.GetPixel(360, 200).ToArgb());
        int differences = 0;
        Rectangle where = Rectangle.Empty;
        for (int y = 0; y < surface.Height; y++)
        {
            for (int x = 0; x < surface.Width; x++)
            {
                if (surface.GetPixel(x, y).ToArgb() != full.GetPixel(x, y).ToArgb())
                {
                    differences++;
                    where = where.IsEmpty ? new Rectangle(x, y, 1, 1) : Rectangle.Union(where, new Rectangle(x, y, 1, 1));
                }
            }
        }

        Assert.True(differences == 0, $"{differences} pixels differ in {where}");
    }

    [Fact]
    public void Scale2_InputIsInLogicalUnits()
    {
        Platform.WindowScale = 2f;
        Button button = new() { Bounds = new Rectangle(40, 30, 50, 20), Text = "OK" };
        using Form form = CreateForm(new Size(100, 80), button);
        int clicks = 0;
        button.Click += (s, e) => clicks++;

        WindowOf(form).Click(45, 35);
        DoEvents();
        Assert.Equal(1, clicks);

        WindowOf(form).Click(91, 35);
        DoEvents();
        Assert.Equal(1, clicks);
    }

    [Fact]
    public void ScaleChange_ReallocatesTheSurface()
    {
        Panel red = new() { Bounds = new Rectangle(10, 10, 20, 20), BackColor = Color.Red };
        using Form form = CreateForm(new Size(100, 80), red);
        HeadlessWindow window = WindowOf(form);
        Assert.Equal(new Size(100, 80), window.Surface!.Size);

        window.SetScale(1.5f);
        DoEvents();
        Assert.Equal(new Size(150, 120), window.Surface!.Size);
        Assert.True(IsColor(window.Surface.GetPixel(16, 16), Color.Red));
        Assert.True(IsColor(window.Surface.GetPixel(44, 44), Color.Red));
        Assert.True(IsColor(window.Surface.GetPixel(46, 46), Color.White));
    }

    [Fact]
    public void Scale2_CreateGraphicsDrawsInLogicalUnits()
    {
        Platform.WindowScale = 2f;
        Panel panel = new() { Bounds = new Rectangle(10, 10, 40, 40), BackColor = Color.White };
        using Form form = CreateForm(new Size(100, 80), panel);
        using (Graphics g = panel.CreateGraphics())
        {
            g.FillRectangle(Brushes.Blue, 0, 0, 5, 5);
        }

        DoEvents();
        Bitmap surface = WindowOf(form).Surface!;
        Assert.True(IsColor(surface.GetPixel(20, 20), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(29, 29), Color.Blue));
        Assert.True(IsColor(surface.GetPixel(30, 30), Color.White));
    }

    [Fact]
    public void Scale2_PaintHandlersThatResetTheTransformStayInLogicalUnits()
    {
        Platform.WindowScale = 2f;
        Panel panel = new() { Bounds = new Rectangle(0, 0, 40, 40), BackColor = Color.White };
        panel.Paint += (s, e) =>
        {
            e.Graphics.ResetTransform();
            e.Graphics.FillRectangle(Brushes.Green, 0, 0, 10, 10);
        };
        using Form form = CreateForm(new Size(100, 80), panel);
        Bitmap surface = WindowOf(form).Surface!;
        Assert.True(IsColor(surface.GetPixel(19, 19), Color.Green));
        Assert.True(IsColor(surface.GetPixel(20, 20), Color.White));
    }

    [Fact]
    public void TextEditing_FollowsTheFocusedEditor()
    {
        TextBox text = new() { Bounds = new Rectangle(10, 10, 100, 23) };
        TextBox readOnly = new() { Bounds = new Rectangle(10, 40, 100, 23), ReadOnly = true };
        ComboBox combo = new() { Bounds = new Rectangle(10, 70, 100, 23) };
        ComboBox list = new() { Bounds = new Rectangle(10, 100, 100, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        NumericUpDown number = new() { Bounds = new Rectangle(10, 130, 100, 23) };
        Button button = new() { Bounds = new Rectangle(10, 160, 100, 23) };
        using Form form = CreateForm(new Size(200, 200), text, readOnly, combo, list, number, button);
        HeadlessWindow window = WindowOf(form);

        text.Focus();
        DoEvents();
        Assert.True(window.TextEditing);
        Assert.True(new Rectangle(10, 10, 100, 23).IntersectsWith(window.TextEditingCaret));

        button.Focus();
        DoEvents();
        Assert.False(window.TextEditing);

        readOnly.Focus();
        DoEvents();
        Assert.False(window.TextEditing);

        combo.Focus();
        DoEvents();
        Assert.True(window.TextEditing);

        list.Focus();
        DoEvents();
        Assert.False(window.TextEditing);

        number.Focus();
        DoEvents();
        Assert.True(window.TextEditing);

        text.Focus();
        DoEvents();
        Assert.True(window.TextEditing);
    }

    [Fact]
    public void AcceptsTextEditingAt_IsTrueOnWritableTextEditorsOnly()
    {
        // The browser backend opens the on-screen keyboard when a tap on one of these lifts (winforms-nt.js).
        TextBox text = new() { Bounds = new Rectangle(10, 10, 100, 23) };
        TextBox readOnly = new() { Bounds = new Rectangle(10, 40, 100, 23), ReadOnly = true };
        TextBox disabled = new() { Bounds = new Rectangle(10, 70, 100, 23), Enabled = false };
        Button button = new() { Bounds = new Rectangle(120, 10, 70, 23) };
        ComboBox editable = new() { Bounds = new Rectangle(120, 40, 70, 23) };
        ComboBox list = new() { Bounds = new Rectangle(120, 70, 70, 23), DropDownStyle = ComboBoxStyle.DropDownList };
        NumericUpDown number = new() { Bounds = new Rectangle(10, 100, 100, 23) };
        using Form form = CreateForm(new Size(200, 140), text, readOnly, disabled, button, editable, list, number);
        NTTopLevelWindow window = form.NTOwnWindow!;

        Assert.True(window.AcceptsTextEditingAt(new Point(20, 20)));
        Assert.False(window.AcceptsTextEditingAt(new Point(20, 50)));
        Assert.False(window.AcceptsTextEditingAt(new Point(20, 80)));
        Assert.False(window.AcceptsTextEditingAt(new Point(130, 20)));
        Assert.True(window.AcceptsTextEditingAt(new Point(130, 50)));
        Assert.False(window.AcceptsTextEditingAt(new Point(130, 80)));
        Assert.True(window.AcceptsTextEditingAt(new Point(20, 110)));
        Assert.False(window.AcceptsTextEditingAt(new Point(195, 130)));
    }

    [Fact]
    public void TouchPanTarget_IsTheScrollingContainer_ExceptOnDraggedParts()
    {
        Panel panel = new() { Bounds = new Rectangle(0, 0, 150, 100), AutoScroll = true };
        Button inner = new() { Bounds = new Rectangle(10, 10, 80, 23) };
        Label tall = new() { Bounds = new Rectangle(0, 0, 400, 600), Text = "" };
        panel.Controls.Add(inner);
        panel.Controls.Add(tall);
        // A scroll bar is dragged; its container (that hosts a visible scroll bar) is panned elsewhere.
        Panel barHost = new() { Bounds = new Rectangle(155, 0, 40, 100) };
        VScrollBar bar = new() { Bounds = new Rectangle(5, 0, 17, 100) };
        barHost.Controls.Add(bar);
        Button outside = new() { Bounds = new Rectangle(10, 120, 80, 23) };
        ComboBox combo = new() { Bounds = new Rectangle(10, 150, 80, 23) };
        using Form form = CreateForm(new Size(200, 200), panel, barHost, outside, combo);
        NTTopLevelWindow window = form.NTOwnWindow!;

        Assert.Same(panel, window.GetTouchPanTarget(new Point(20, 15)));
        Assert.Same(panel, window.GetTouchPanTarget(new Point(120, 60)));
        Assert.Null(window.GetTouchPanTarget(new Point(165, 50)));
        Assert.Same(barHost, window.GetTouchPanTarget(new Point(190, 50)));
        Assert.Null(window.GetTouchPanTarget(new Point(20, 125)));
        Assert.Null(window.GetTouchPanTarget(new Point(20, 155)));

        window.TouchPan(panel, new Point(20, 15), 0, -50);
        DoEvents();
        Assert.Equal(-50, panel.AutoScrollPosition.Y);

        window.TouchPan(panel, new Point(20, 15), 30, 0);
        DoEvents();
        Assert.Equal(-30, panel.AutoScrollPosition.X);
        Assert.Equal(-50, panel.AutoScrollPosition.Y);
    }

    [Fact]
    public void HasContextMenuAt_LooksForAContextMenuStrip()
    {
        Panel withMenu = new() { Bounds = new Rectangle(0, 0, 100, 50), ContextMenuStrip = new ContextMenuStrip() };
        Button child = new() { Bounds = new Rectangle(5, 5, 50, 20) };
        withMenu.Controls.Add(child);
        Panel without = new() { Bounds = new Rectangle(0, 60, 100, 50) };
        using Form form = CreateForm(new Size(200, 200), withMenu, without);
        NTTopLevelWindow window = form.NTOwnWindow!;

        Assert.True(window.HasContextMenuAt(new Point(10, 10)));
        Assert.True(window.HasContextMenuAt(new Point(80, 40)));
        Assert.False(window.HasContextMenuAt(new Point(10, 70)));
    }
}
