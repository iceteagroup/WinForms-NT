// Copyright (c) Ice Tea Group LLC. Licensed under the MIT license.

using System.Drawing.Drawing2D;

namespace System.Windows.Forms.Tests;

/// <summary>
///  What a control leaves set on e.Graphics ends with its painting: in Windows Forms each control gets a Graphics of its
///  own. The other controls and the window frame are the same as beside a control that restores everything.
/// </summary>
public class PaintGraphicsStateTests : HeadlessTest
{
    public static TheoryData<string, float> Cases()
    {
        TheoryData<string, float> cases = new();
        foreach (string name in new[] { "PageUnit", "PageScale", "BeginContainer", "Save", "Transform and clip", "Interpolation", "Compositing" })
        {
            cases.Add(name, 1f);
            cases.Add(name, 1.5f);
        }

        return cases;
    }

    private static void Leave(string name, Graphics g)
    {
        switch (name)
        {
            case "PageUnit":
                g.PageUnit = GraphicsUnit.Millimeter;
                break;
            case "PageScale":
                g.PageScale = 3;
                break;
            case "BeginContainer":
                g.TranslateTransform(7, 5);
                g.BeginContainer();
                break;
            case "Save":
                g.Save();
                g.PageUnit = GraphicsUnit.Inch;
                break;
            case "Transform and clip":
                g.RotateTransform(30);
                g.SetClip(new Rectangle(0, 0, 1, 1));
                break;
            case "Interpolation":
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                break;
            case "Compositing":
                g.CompositingMode = CompositingMode.SourceCopy;
                g.CompositingQuality = CompositingQuality.GammaCorrected;
                break;
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void StateLeftByAControl_DoesNotReachTheOthersOrTheFrame(string name, float scale)
    {
        int[] expected = Render(null, scale, name);
        int[] actual = Render(name, scale, name);
        Assert.Equal(expected.Length, actual.Length);
        Assert.Equal(0, expected.Zip(actual).Count(p => p.First != p.Second));
    }

    private static int[] Render(string? left, float scale, string file)
    {
        Application.SetTheme("windows11-light");
        Platform.WindowScale = scale;
        using Bitmap picture = new(5, 5);
        picture.SetPixel(2, 2, Color.Red);
        using Form form = new()
        {
            Text = "Caption",
            StartPosition = FormStartPosition.Manual,
            Location = new Point(10, 10),
            ClientSize = new Size(260, 150),
        };

        // Children are painted from the last to the first: the panel that leaves its state comes before the others.
        Panel sibling = new() { Bounds = new Rectangle(130, 10, 110, 60), BackColor = Color.White };
        sibling.Paint += (_, e) =>
        {
            e.Graphics.DrawImage(picture, new Rectangle(5, 5, 40, 40));
            using SolidBrush half = new(Color.FromArgb(128, Color.Blue));
            e.Graphics.FillEllipse(half, 50, 5, 45, 45);
        };
        Button button = new() { Bounds = new Rectangle(130, 90, 100, 30), Text = "Button" };
        Panel first = new() { Bounds = new Rectangle(10, 10, 100, 100), BackColor = Color.LightGreen };
        first.Paint += (_, e) =>
        {
            if (left is not null)
            {
                Leave(left, e.Graphics);
            }
        };
        form.Controls.AddRange([sibling, button, first]);
        form.Show();
        form.Refresh();
        Bitmap surface = Snapshot(form, $"PaintState_{file}_{scale}{(left is null ? "_expected" : "")}");
        int[] pixels = new int[surface.Width * surface.Height];
        for (int y = 0; y < surface.Height; y++)
        {
            for (int x = 0; x < surface.Width; x++)
            {
                pixels[(y * surface.Width) + x] = surface.GetPixel(x, y).ToArgb();
            }
        }

        return pixels;
    }
}
